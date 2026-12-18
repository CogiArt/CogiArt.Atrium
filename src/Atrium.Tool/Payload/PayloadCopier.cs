// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Atrium.Tool.Cli;
using Atrium.Tool.Constants;
using Atrium.Tool.Paths;

namespace Atrium.Tool.Payload;

/// <summary>
/// Copies a verified payload into an administrator-only folder, hashing every file through the one handle it is copied from
/// (opened without write or delete sharing, refused when it is a link) and comparing with the manifest held in memory, so a payload
/// changed after its verification is refused. payload.json is written from that manifest, never copied from the payload folder.
/// </summary>
public static class PayloadCopier
{
    private const char Separator = '/';
    private static readonly Encoding Utf8WithoutBom = new UTF8Encoding(false);

    public static void Copy(string payloadDir, string targetDir, PayloadManifest manifest)
    {
        foreach (var file in manifest.Files)
        {
            var relative = file.Path.Replace(Separator, Path.DirectorySeparatorChar);
            var source = Path.Combine(payloadDir, relative);
            var target = Path.Combine(targetDir, relative);
            PathGuard.EnsureNoReparsePoint(source);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            using var input = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (File.GetAttributes(input.SafeFileHandle).HasFlag(FileAttributes.ReparsePoint))
            {
                throw Changed(file.Path, "became a link");
            }

            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            using (var output = new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                var buffer = new byte[Environment.SystemPageSize];
                int read;
                while ((read = input.Read(buffer)) > 0)
                {
                    hash.AppendData(buffer, 0, read);
                    output.Write(buffer, 0, read);
                }
            }

            var actual = Convert.ToHexStringLower(hash.GetHashAndReset());
            if (!string.Equals(actual, file.Sha256, StringComparison.Ordinal))
            {
                throw Changed(file.Path, "changed after it was verified");
            }
        }

        File.WriteAllText(
            Path.Combine(targetDir, PayloadManifest.FileName),
            JsonSerializer.Serialize(manifest, PayloadJson.Default.PayloadManifest),
            Utf8WithoutBom);
    }

    private static AtriumToolException Changed(string path, string what) =>
        new(AtriumExitCode.Error, $"Payload refused: {path} {what}. Nothing was changed.");
}
