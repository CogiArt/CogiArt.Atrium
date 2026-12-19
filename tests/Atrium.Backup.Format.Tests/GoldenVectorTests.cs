// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Text;
using Atrium.Backup.Format.Archive;
using Atrium.Backup.Format.Constants;
using Atrium.Backup.Format.Header;
using Atrium.Backup.Format.Recovery;
using Atrium.Backup.Format.Wraps;
using Shouldly;

namespace Atrium.Backup.Format.Tests;

[TestFixture]
public class GoldenVectorTests
{
    [Test]
    public void Golden_vectors_decrypt_with_each_wrap()
    {
        using var reader = AtrbakFileReader.Open(File.OpenRead(GoldenVector.FilePath));
        var header = reader.Header;
        header.App.ShouldBe("golden");
        header.Sections.Select(section => section.Kind).ShouldBe(["dump", "counts", "keyring", "certificate"]);
        using var recovery = RecoveryKeyPair.FromScalar(GoldenVector.RecoveryScalar);
        var machine = header.DataKey.Wraps.Single(wrap => wrap.Kind == WrapKinds.Machine);
        var recoveryWrap = header.DataKey.Wraps.Single(wrap => wrap.Kind == WrapKinds.Recovery);
        var app = header.DataKey.Wraps.Single(wrap => wrap.Kind == WrapKinds.App);
        recoveryWrap.KeyId.ShouldBe(recovery.Fingerprint);
        var keys = new[]
        {
            DataKeyWrap.Unwrap(machine, GoldenVector.MachineKey),
            RecoveryWrap.Unwrap(recoveryWrap, recovery.PrivateKey),
            DataKeyWrap.Unwrap(app, GoldenVector.AppKey),
        };

        foreach (var key in keys)
        {
            key.ShouldBe(GoldenVector.DataKey);
            Extract(reader, 0, key).ShouldBe(GoldenVector.Dump);
            Encoding.UTF8.GetString(Extract(reader, 1, key)).ShouldBe(GoldenVector.CountsText);
            Extract(reader, 2, key).ShouldBe(GoldenVector.Keyring);
        }

        header.CertificateKey!.Wraps.Select(wrap => wrap.Kind).ShouldBe([WrapKinds.Machine, WrapKinds.Recovery]);
        foreach (var certificateKey in new[]
        {
            DataKeyWrap.Unwrap(header.CertificateKey.Wraps[0], GoldenVector.MachineKey),
            RecoveryWrap.Unwrap(header.CertificateKey.Wraps[1], recovery.PrivateKey),
        })
        {
            Encoding.UTF8.GetString(Extract(reader, 3, certificateKey)).ShouldBe(GoldenVector.CertificateText);
        }
    }

    [Test]
    public void Golden_recovery_text_is_stable()
    {
        RecoveryKeyText.Format(GoldenVector.RecoveryScalar).ShouldBe(File.ReadAllText(Path.Combine(Path.GetDirectoryName(GoldenVector.FilePath)!, "golden-recovery-key.txt")).Trim());
    }

    [Test]
    public void File_with_a_trailing_byte_or_a_missing_byte_is_refused()
    {
        var bytes = File.ReadAllBytes(GoldenVector.FilePath);

        Should.Throw<InvalidDataException>(() => AtrbakFileReader.Open(new MemoryStream([.. bytes, 0])));
        Should.Throw<InvalidDataException>(() => AtrbakFileReader.Open(new MemoryStream(bytes[..^1])));
    }

    [Test]
    public void Flipped_bit_in_a_golden_section_fails_authentication()
    {
        var bytes = File.ReadAllBytes(GoldenVector.FilePath);
        bytes[^20] ^= 1;
        using var reader = AtrbakFileReader.Open(new MemoryStream(bytes));

        Should.Throw<System.Security.Cryptography.CryptographicException>(() => Extract(reader, 3, DataKeyWrap.Unwrap(reader.Header.CertificateKey!.Wraps[0], GoldenVector.MachineKey)));
    }

    [Test]
    public void Writer_and_reader_agree_without_the_committed_file()
    {
        using var output = new MemoryStream();
        var template = Template(GoldenVector.DataKey, GoldenVector.CertificateKey, RecoveryKeyPair.Generate());

        AtrbakFileWriter.Write(output, template, GoldenVector.DataKey, GoldenVector.CertificateKey, Sources(), () => new MemoryStream());

        using var reader = AtrbakFileReader.Open(new MemoryStream(output.ToArray()));
        Extract(reader, 0, GoldenVector.DataKey).ShouldBe(GoldenVector.Dump);
        reader.Header.Sections[0].PlaintextBytes.ShouldBe(GoldenVector.Dump.Length);
    }

    [Test]
    [Explicit("Writes tests/golden/golden-v1.atrbak; run only to change the format deliberately, then commit the result.")]
    public void Generate_golden_file()
    {
        using var recovery = RecoveryKeyPair.FromScalar(GoldenVector.RecoveryScalar);
        var folder = Path.GetFullPath(Path.Combine(TestContext.CurrentContext.TestDirectory, "..", "..", "..", "..", "golden"));
        Directory.CreateDirectory(folder);
        using (var output = File.Create(Path.Combine(folder, GoldenVector.FileName)))
        {
            AtrbakFileWriter.Write(output, Template(GoldenVector.DataKey, GoldenVector.CertificateKey, recovery), GoldenVector.DataKey, GoldenVector.CertificateKey, Sources(), () => new MemoryStream());
        }

        File.WriteAllText(Path.Combine(folder, "golden-recovery-key.txt"), RecoveryKeyText.Format(GoldenVector.RecoveryScalar) + "\n");
    }

    private static BackupHeader Template(byte[] dataKey, byte[] certificateKey, RecoveryKeyPair recovery) => new(
        BackupFormatConstants.HeaderFormatVersion,
        "golden",
        null,
        DateTimeOffset.UnixEpoch,
        "nightly",
        "19.0",
        "19.0",
        BackupFormatConstants.ChunkSizeBytes,
        new KeyWraps(
        [
            DataKeyWrap.Wrap(WrapKinds.Machine, GoldenVector.MachineKeyId, GoldenVector.MachineKey, dataKey),
            RecoveryWrap.Wrap(recovery.PublicKey, dataKey),
            DataKeyWrap.Wrap(WrapKinds.App, GoldenVector.AppKeyId, GoldenVector.AppKey, dataKey),
        ]),
        new KeyWraps(
        [
            DataKeyWrap.Wrap(WrapKinds.Machine, GoldenVector.MachineKeyId, GoldenVector.MachineKey, certificateKey),
            RecoveryWrap.Wrap(recovery.PublicKey, certificateKey),
        ]),
        []);

    private static SectionSource[] Sources() =>
    [
        new("dump", "data", new MemoryStream(GoldenVector.Dump)),
        new("counts", "data", new MemoryStream(Encoding.UTF8.GetBytes(GoldenVector.CountsText))),
        new("keyring", "data", new MemoryStream(GoldenVector.Keyring)),
        new("certificate", "certificate", new MemoryStream(Encoding.UTF8.GetBytes(GoldenVector.CertificateText))),
    ];

    private static byte[] Extract(AtrbakFileReader reader, int index, byte[] key)
    {
        using var plain = new MemoryStream();
        reader.ExtractSection(index, key, plain);
        return plain.ToArray();
    }
}
