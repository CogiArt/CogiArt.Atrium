// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Backup.Format.Constants;

namespace Atrium.Backup.Format.Tests;

/// <summary>
/// The fixed keys and contents of the committed golden file tests/golden/golden-v1.atrbak. The keys are public test values with no
/// meaning anywhere else; CogiArt.Common reads the same file to prove its reader agrees with this one.
/// </summary>
internal static class GoldenVector
{
    internal const string FileName = "golden-v1.atrbak";
    internal const string MachineKeyId = "golden-machine";
    internal const string AppKeyId = "golden";
    internal const string CountsText = "golden_table 3\n";
    internal const string CertificateText = "golden certificate and its password";
    private const int DumpBytes = BackupFormatConstants.ChunkSizeBytes + 17;
    private const int KeyringBytes = 300;
    private const int PatternModulus = 251;

    internal static byte[] DataKey => Sequence(0);

    internal static byte[] CertificateKey => Sequence(10);

    internal static byte[] MachineKey => Sequence(20);

    internal static byte[] AppKey => Sequence(30);

    internal static byte[] RecoveryScalar => Sequence(40);

    internal static byte[] Dump => Pattern(DumpBytes, 1);

    internal static byte[] Keyring => Pattern(KeyringBytes, 7);

    internal static string FilePath => Path.Combine(TestContext.CurrentContext.TestDirectory, "golden", FileName);

    private static byte[] Sequence(int start) => Enumerable.Range(0, BackupFormatConstants.KeySizeBytes).Select(index => (byte)(start + index + 1)).ToArray();

    private static byte[] Pattern(int length, int step) => Enumerable.Range(0, length).Select(index => (byte)((index * step) % PatternModulus)).ToArray();
}
