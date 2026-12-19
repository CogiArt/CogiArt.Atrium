// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Atrium.Tool.Tests.Payload;

/// <summary>
/// Writes a small payload folder with minimal PE files of a chosen machine and a matching payload.json, for verifier tests.
/// </summary>
public static class FakePayload
{
    public const ushort X64 = 0x8664;
    public const ushort Arm64 = 0xAA64;
    public const ushort AnyCpu = 0x014C;

    private const int PeOffset = 0x80;
    private const int Size = 0x200;
    private const ushort Pe32Plus = 0x20B;
    private const int OptionalHeader = 24;
    private const int ClrDirectory = 112 + (14 * 8);

    public static void WritePe(string path, ushort machine, bool managed = false)
    {
        var bytes = new byte[Size];
        bytes[0] = (byte)'M';
        bytes[1] = (byte)'Z';
        BitConverter.GetBytes(PeOffset).CopyTo(bytes, 0x3C);
        bytes[PeOffset] = (byte)'P';
        bytes[PeOffset + 1] = (byte)'E';
        BitConverter.GetBytes(machine).CopyTo(bytes, PeOffset + 4);
        BitConverter.GetBytes(Pe32Plus).CopyTo(bytes, PeOffset + OptionalHeader);
        if (managed)
        {
            BitConverter.GetBytes(0x2000).CopyTo(bytes, PeOffset + OptionalHeader + ClrDirectory);
        }

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, bytes);
    }

    public static void Create(string root, string rid = "win-x64", ushort machine = X64)
    {
        WritePe(Path.Combine(root, "tool", "atrium.exe"), machine);
        WritePe(Path.Combine(root, "keyhelper", "atrium-keyhelper.exe"), machine);
        WritePe(Path.Combine(root, "pgsql", "bin", "postgres.exe"), machine);
        WritePe(Path.Combine(root, "pgsql", "bin", "managed.dll"), AnyCpu, managed: true);
        Directory.CreateDirectory(Path.Combine(root, "pgsql", "share"));
        File.WriteAllText(Path.Combine(root, "pgsql", "share", "postgres.bki"), "data");
        WriteManifest(root, rid);
    }

    public static void WriteManifest(string root, string rid, params string[] skip) => WriteManifest(root, rid, null, skip);

    public static void WriteManifest(string root, string rid, JsonObject? stt, params string[] skip)
    {
        var files = new JsonArray();
        foreach (var file in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
        {
            var relative = Path.GetRelativePath(root, file).Replace('\\', '/');
            if (relative == "payload.json" || skip.Contains(relative))
            {
                continue;
            }

            files.Add(new JsonObject { ["path"] = relative, ["sha256"] = Sha256(file) });
        }

        var manifest = new JsonObject
        {
            ["atriumVersion"] = "1.0.0",
            ["rid"] = rid,
            ["postgres"] = new JsonObject { ["major"] = 19, ["version"] = "19.0", ["sha256"] = new string('a', 64) },
            ["files"] = files,
        };
        if (stt is not null)
        {
            manifest["stt"] = stt;
        }

        File.WriteAllText(Path.Combine(root, "payload.json"), manifest.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
    }

    public static string Sha256(string path) => Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(path)));
}
