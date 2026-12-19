// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Backup.Format.Archive;
using Atrium.Backup.Format.Header;
using Atrium.Backup.Format.Recovery;
using Atrium.Backup.Format.Wraps;
using Shouldly;

namespace Atrium.Backup.Format.Tests;

[TestFixture]
public class RewrapTests
{
    [Test]
    public void New_recovery_wrap_opens_the_unchanged_sections_and_the_old_key_no_longer_fits()
    {
        using var source = AtrbakFileReader.Open(File.OpenRead(GoldenVector.FilePath));
        using var newKey = RecoveryKeyPair.Generate();
        KeyWraps Replace(KeyWraps wraps, byte[] key) => new([.. wraps.Wraps.Where(wrap => wrap.Kind != WrapKinds.Recovery), RecoveryWrap.Wrap(newKey.PublicKey, key)]);
        using var output = new MemoryStream();

        AtrbakRewrap.Write(source, output, Replace(source.Header.DataKey, GoldenVector.DataKey), Replace(source.Header.CertificateKey!, GoldenVector.CertificateKey));

        output.Position = 0;
        using var rewritten = AtrbakFileReader.Open(output, leaveOpen: true);
        rewritten.Header.Sections.ShouldBe(source.Header.Sections);
        var recovery = rewritten.Header.DataKey.Wraps.Single(wrap => wrap.Kind == WrapKinds.Recovery);
        recovery.KeyId.ShouldBe(newKey.Fingerprint);
        var dataKey = RecoveryWrap.Unwrap(recovery, newKey.PrivateKey);
        dataKey.ShouldBe(GoldenVector.DataKey);
        using var dump = new MemoryStream();
        rewritten.ExtractSection(0, dataKey, dump);
        dump.ToArray().ShouldBe(GoldenVector.Dump);
        using var oldKey = RecoveryKeyPair.FromScalar(GoldenVector.RecoveryScalar);
        Should.Throw<Exception>(() => RecoveryWrap.Unwrap(recovery, oldKey.PrivateKey));
    }

    [Test]
    public void Certificate_keys_must_match_the_file()
    {
        using var source = AtrbakFileReader.Open(File.OpenRead(GoldenVector.FilePath));

        Should.Throw<InvalidDataException>(() => AtrbakRewrap.Write(source, new MemoryStream(), source.Header.DataKey, null));
    }
}
