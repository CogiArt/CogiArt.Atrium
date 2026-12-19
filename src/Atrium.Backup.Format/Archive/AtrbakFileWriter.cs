// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Security.Cryptography;
using Atrium.Backup.Format.Constants;
using Atrium.Backup.Format.Header;
using Atrium.Backup.Format.Stream;

namespace Atrium.Backup.Format.Archive;

/// <summary>
/// Writes a whole .atrbak file: header frame, then the sections in the listed order. The header names every section's plaintext size and
/// SHA-256, which are only known after encrypting, so each section is encrypted into a temporary stream first and the file is the header
/// followed by those bodies (extra disk only while writing). Every section gets its own key from the data key or the certificate key.
/// </summary>
public static class AtrbakFileWriter
{
    public const string DataKeyName = "data";
    public const string CertificateKeyName = "certificate";

    /// <param name="output">Receives the file.</param>
    /// <param name="template">Header fields except the sections; the key wraps are the ones to write.</param>
    /// <param name="dataKey">Random 256-bit key of the dump, counts and key ring sections.</param>
    /// <param name="certificateKey">Own key of the certificate section; null without one.</param>
    /// <param name="sources">Sections in file order; their plaintext streams are disposed by the writer, also when it fails.</param>
    /// <param name="createTemp">Creates a temporary, read-write, seekable stream that deletes itself when disposed.</param>
    public static void Write(
        System.IO.Stream output, BackupHeader template, byte[] dataKey, byte[]? certificateKey, IReadOnlyList<SectionSource> sources, Func<System.IO.Stream> createTemp)
    {
        var bodies = new List<System.IO.Stream>();
        try
        {
            var infos = new List<SectionInfo>();
            foreach (var source in sources)
            {
                var key = source.Key == CertificateKeyName ? certificateKey ?? throw new ArgumentException("A certificate section needs a certificate key.") : dataKey;
                var body = createTemp();
                bodies.Add(body);
                using var writer = new AtrbakStreamWriter(body, SectionKey.Derive(key, source.Kind), leaveOpen: true);
                source.Plaintext.CopyTo(writer);
                writer.Complete();
                infos.Add(new SectionInfo(source.Kind, source.Key, writer.PlaintextBytes, Convert.ToHexStringLower(writer.Sha256!)));
            }

            var header = HeaderValidator.Validate(template with { Sections = infos });
            HeaderCodec.Write(output, HeaderJson.Serialize(header));
            foreach (var body in bodies)
            {
                body.Position = 0;
                body.CopyTo(output);
            }
        }
        finally
        {
            foreach (var body in bodies)
            {
                body.Dispose();
            }

            foreach (var source in sources)
            {
                source.Plaintext.Dispose();
            }
        }
    }
}
