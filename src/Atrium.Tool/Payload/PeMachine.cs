// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

namespace Atrium.Tool.Payload;

/// <summary>
/// Reads the machine type and the managed (CLR header) flag of a PE file, and decides whether it runs on a Windows runtime
/// identifier: native files of exactly that machine, or pure IL (AnyCPU) managed files. Origin: Distill's Assert-PeMachine.ps1.
/// </summary>
public static class PeMachine
{
    public const ushort X64 = 0x8664;
    public const ushort Arm64 = 0xAA64;
    public const ushort AnyCpu = 0x014C;

    private const string X64Rid = "win-x64";
    private const string Arm64Rid = "win-arm64";
    private const ushort DosSignature = 0x5A4D;
    private const uint PeSignature = 0x4550;
    private const ushort Pe32PlusMagic = 0x20B;
    private const int PeHeaderOffsetPosition = 0x3C;
    private const int OptionalHeaderOffset = 24;
    private const int DataDirectoryOffsetPe32Plus = 112;
    private const int DataDirectoryOffsetPe32 = 96;
    private const int ClrDataDirectoryIndex = 14;
    private const int DataDirectoryEntrySize = 8;
    private const int MinimumLength = 64;

    public static ushort ForRid(string rid) => rid switch
    {
        X64Rid => X64,
        Arm64Rid => Arm64,
        _ => throw new ArgumentException($"{rid} is not a Windows runtime identifier Atrium ships.", nameof(rid)),
    };

    public static (ushort Machine, bool Managed)? Read(string path)
    {
        using var stream = File.OpenRead(path);
        using var reader = new BinaryReader(stream);
        if (stream.Length < MinimumLength || reader.ReadUInt16() != DosSignature)
        {
            return null;
        }

        stream.Position = PeHeaderOffsetPosition;
        var peOffset = reader.ReadInt32();
        if (peOffset <= 0 || (long)peOffset + OptionalHeaderOffset + DataDirectoryOffsetPe32Plus + ((ClrDataDirectoryIndex + 1) * DataDirectoryEntrySize) > stream.Length)
        {
            return null;
        }

        stream.Position = peOffset;
        if (reader.ReadUInt32() != PeSignature)
        {
            return null;
        }

        var machine = reader.ReadUInt16();
        stream.Position = peOffset + OptionalHeaderOffset;
        var dataDirectory = reader.ReadUInt16() == Pe32PlusMagic ? DataDirectoryOffsetPe32Plus : DataDirectoryOffsetPe32;
        stream.Position = peOffset + OptionalHeaderOffset + dataDirectory + (ClrDataDirectoryIndex * DataDirectoryEntrySize);
        return (machine, reader.ReadUInt32() != 0);
    }

    public static bool RunsOn((ushort Machine, bool Managed) info, string rid) =>
        info.Machine == ForRid(rid) || (info.Managed && info.Machine == AnyCpu);
}
