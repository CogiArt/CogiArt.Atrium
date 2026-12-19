// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Security.Cryptography;
using Atrium.Backup.Format.Constants;
using Atrium.Backup.Format.Header;
using Atrium.Backup.Format.Recovery;
using Atrium.Backup.Format.Stream;
using Atrium.Backup.Format.Wraps;
using Shouldly;

namespace Atrium.Backup.Format.Tests;

[TestFixture]
public class WrapTests
{
    private static byte[] NewKey() => RandomNumberGenerator.GetBytes(BackupFormatConstants.KeySizeBytes);

    [Test]
    public void Any_single_wrap_opens_body()
    {
        var dataKey = NewKey();
        var machine = NewKey();
        var app = NewKey();
        using var recovery = RecoveryKeyPair.Generate();
        var wraps = new[]
        {
            DataKeyWrap.Wrap(WrapKinds.Machine, "machine-1", machine, dataKey),
            RecoveryWrap.Wrap(recovery.PublicKey, dataKey),
            DataKeyWrap.Wrap(WrapKinds.App, "pennino", app, dataKey),
        };
        var body = Seal(SectionKey.Derive(dataKey, "dump"), "hello dump");

        Open(DataKeyWrap.Unwrap(wraps[0], machine), body).ShouldBe("hello dump");
        Open(RecoveryWrap.Unwrap(wraps[1], recovery.PrivateKey), body).ShouldBe("hello dump");
        Open(DataKeyWrap.Unwrap(wraps[2], app), body).ShouldBe("hello dump");
        wraps[1].KeyId.ShouldBe(recovery.Fingerprint);
        wraps[1].EphemeralPublicKey.ShouldNotBeNull();
        wraps[0].EphemeralPublicKey.ShouldBeNull();
    }

    [Test]
    public void Wrong_wrapping_key_or_changed_context_fails()
    {
        var dataKey = NewKey();
        var wrap = DataKeyWrap.Wrap(WrapKinds.Machine, "machine-1", NewKey(), dataKey);

        Should.Throw<CryptographicException>(() => DataKeyWrap.Unwrap(wrap, NewKey()));
        var machine = NewKey();
        var good = DataKeyWrap.Wrap(WrapKinds.Machine, "machine-1", machine, dataKey);
        Should.Throw<CryptographicException>(() => DataKeyWrap.Unwrap(good with { KeyId = "machine-2" }, machine));
        Should.Throw<CryptographicException>(() => DataKeyWrap.Unwrap(good with { Kind = WrapKinds.App }, machine));
    }

    [Test]
    public void Another_recovery_key_cannot_open_a_recovery_wrap()
    {
        using var recovery = RecoveryKeyPair.Generate();
        using var other = RecoveryKeyPair.Generate();
        var wrap = RecoveryWrap.Wrap(recovery.PublicKey, NewKey());

        Should.Throw<CryptographicException>(() => RecoveryWrap.Unwrap(wrap, other.PrivateKey));
    }

    [Test]
    public void App_key_cannot_open_certificate_section()
    {
        var certificateKey = NewKey();
        var app = NewKey();
        using var recovery = RecoveryKeyPair.Generate();
        var sections = new[] { new SectionInfo("certificate", "certificate", 4, new string('0', 64)) };
        var machineAndRecovery = new KeyWraps([DataKeyWrap.Wrap(WrapKinds.Machine, "machine-1", NewKey(), certificateKey), RecoveryWrap.Wrap(recovery.PublicKey, certificateKey)]);
        var withAppWrap = new KeyWraps([.. machineAndRecovery.Wraps, DataKeyWrap.Wrap(WrapKinds.App, "pennino", app, certificateKey)]);

        HeaderJson.Parse(HeaderJson.Serialize(Header(machineAndRecovery, sections))).CertificateKey!.Wraps.ShouldNotContain(wrap => wrap.Kind == WrapKinds.App);
        Should.Throw<InvalidDataException>(() => HeaderJson.Parse(HeaderJson.Serialize(Header(machineAndRecovery, sections) with { CertificateKey = withAppWrap })));
        var body = Seal(SectionKey.Derive(certificateKey, "certificate"), "cert");
        Should.Throw<CryptographicException>(() => Open(app, body));
    }

    [Test]
    public void Untrusted_header_is_rejected_as_an_invalid_file_never_as_a_null_reference()
    {
        var good = Header(new KeyWraps([new KeyWrap(WrapKinds.Machine, "m", null, "AAAA")]), [new SectionInfo("dump", "data", 5, new string('0', 64))]);

        Should.Throw<InvalidDataException>(() => HeaderJson.Parse("{}"u8));
        Should.Throw<InvalidDataException>(() => HeaderJson.Parse("null"u8));
        Should.Throw<InvalidDataException>(() => HeaderJson.Parse(HeaderJson.Serialize(good with { FormatVersion = 2 })));
        Should.Throw<InvalidDataException>(() => HeaderJson.Parse(HeaderJson.Serialize(good with { Sections = [] })));
        Should.Throw<InvalidDataException>(() => HeaderJson.Parse(HeaderJson.Serialize(good with { Sections = [new SectionInfo("dump", "data", -1, new string('0', 64))] })));
        Should.Throw<InvalidDataException>(() => HeaderJson.Parse(HeaderJson.Serialize(good with { DataKey = new KeyWraps([]) })));
        Should.Throw<InvalidDataException>(() => HeaderJson.Parse(HeaderJson.Serialize(good with { DataKey = new KeyWraps(Enumerable.Repeat(new KeyWrap(WrapKinds.Machine, "m", null, "AAAA"), 17).ToList()) })));
        Should.Throw<InvalidDataException>(() => HeaderJson.Parse(HeaderJson.Serialize(good with { DataKey = new KeyWraps([new KeyWrap(WrapKinds.Recovery, "r", null, "AAAA")]) })));
        var twice = new[] { new SectionInfo("dump", "data", 5, new string('0', 64)), new SectionInfo("dump", "data", 5, new string('0', 64)) };
        Should.Throw<InvalidDataException>(() => HeaderJson.Parse(HeaderJson.Serialize(good with { Sections = twice })));
        Should.Throw<InvalidDataException>(() => HeaderJson.Parse(HeaderJson.Serialize(good with { Sections = [new SectionInfo("certificate", "data", 5, new string('0', 64))] })));
        Should.Throw<InvalidDataException>(() => HeaderJson.Parse(HeaderJson.Serialize(good with { Sections = [new SectionInfo("dump", "certificate", 5, new string('0', 64))], CertificateKey = good.DataKey })));
        Should.Throw<InvalidDataException>(() => DataKeyWrap.Unwrap(new KeyWrap(WrapKinds.Machine, "m", null, "***"), NewKey()));
        Should.Throw<InvalidDataException>(() => RecoveryWrap.Unwrap(new KeyWrap(WrapKinds.Recovery, "r", "AAAA", "AAAA"), RecoveryKeyPair.Generate().PrivateKey));
    }

    [Test]
    public void Recovery_text_round_trip()
    {
        using var pair = RecoveryKeyPair.Generate();

        var text = RecoveryKeyText.Format(pair.Scalar);

        text.Split('-').Length.ShouldBe(14);
        text.ShouldAllBe(character => character == '-' || char.IsAsciiLetterUpper(character) || (character >= '2' && character <= '7'));
        RecoveryKeyText.Parse(text).ShouldBe(pair.Scalar);
        RecoveryKeyText.Parse(text.ToLowerInvariant().Replace("-", " ")).ShouldBe(pair.Scalar);
        using var restored = RecoveryKeyPair.FromScalar(RecoveryKeyText.Parse(text));
        restored.PublicKey.ShouldBe(pair.PublicKey);
        restored.Fingerprint.ShouldBe(pair.Fingerprint);
        var wrap = RecoveryWrap.Wrap(pair.PublicKey, NewKey());
        RecoveryWrap.Unwrap(wrap, restored.PrivateKey).Length.ShouldBe(BackupFormatConstants.KeySizeBytes);
    }

    [Test]
    public void Typo_in_recovery_text_fails_checksum_before_any_key_is_used()
    {
        using var pair = RecoveryKeyPair.Generate();
        var text = RecoveryKeyText.Format(pair.Scalar);
        var typo = (text[0] == 'A' ? 'B' : 'A') + text[1..];

        Should.Throw<RecoveryKeyFormatException>(() => RecoveryKeyText.Parse(typo)).Message.ShouldContain("mistyped");
        Should.Throw<RecoveryKeyFormatException>(() => RecoveryKeyText.Parse(text[..^1])).Message.ShouldContain("length");
        Should.Throw<RecoveryKeyFormatException>(() => RecoveryKeyText.Parse("1" + text[1..])).Message.ShouldContain("not allowed");
        Should.Throw<RecoveryKeyFormatException>(() => RecoveryKeyText.Parse(string.Empty));
    }

    [TestCase(0)]
    [TestCase(1)]
    public void Every_single_character_change_is_caught_including_the_unused_bits_of_the_last_data_character(int lastByte)
    {
        var scalar = Enumerable.Range(1, BackupFormatConstants.KeySizeBytes).Select(value => (byte)value).ToArray();
        scalar[^1] = (byte)(0x80 * lastByte);
        var text = RecoveryKeyText.Format(scalar);
        var changes = 0;
        for (var index = 0; index < text.Length; index++)
        {
            if (text[index] == '-')
            {
                continue;
            }

            var changed = text[..index] + (text[index] == 'A' ? 'B' : 'A') + text[(index + 1)..];
            if (index < text.Length - 4 - 3 && index != text.Length - 1)
            {
                changes++;
            }

            try
            {
                RecoveryKeyText.Parse(changed).ShouldNotBe(scalar);
            }
            catch (RecoveryKeyFormatException)
            {
            }
        }

        changes.ShouldBeGreaterThan(0);
        RecoveryKeyText.Parse(text).ShouldBe(scalar);
        var lastDataIndex = text.Replace("-", string.Empty).Length - 5;
        var plain = text.Replace("-", string.Empty);
        var variant = plain[..lastDataIndex] + (plain[lastDataIndex] == 'A' ? 'Q' : 'A') + plain[(lastDataIndex + 1)..];
        Should.Throw<RecoveryKeyFormatException>(() => RecoveryKeyText.Parse(variant));
    }

    [Test]
    public void Header_json_round_trips_and_a_broken_header_is_an_invalid_file()
    {
        var header = new BackupHeader(
            1, "pennino", null, DateTimeOffset.Parse("2026-12-19T02:30:00+01:00", System.Globalization.CultureInfo.InvariantCulture), "nightly", "19.0", "19.0", BackupFormatConstants.ChunkSizeBytes,
            new KeyWraps([new KeyWrap(WrapKinds.Machine, "machine-1", null, "AAAA")]), null, [new SectionInfo("dump", "data", 5, new string('0', 64))]);

        var json = HeaderJson.Serialize(header);

        System.Text.Encoding.UTF8.GetString(json).ShouldContain("\"formatVersion\":1");
        System.Text.Encoding.UTF8.GetString(json).ShouldNotContain("ephemeralPublicKey");
        HeaderJson.Serialize(HeaderJson.Parse(json)).ShouldBe(json);
        Should.Throw<InvalidDataException>(() => HeaderJson.Parse("{not json"u8));
    }

    private static BackupHeader Header(KeyWraps dataKey, IReadOnlyList<SectionInfo> sections) => new(
        1, "pennino", null, DateTimeOffset.UnixEpoch, "nightly", "19.0", "19.0", BackupFormatConstants.ChunkSizeBytes, dataKey,
        sections.Any(section => section.Key == "certificate") ? dataKey : null, sections);

    private static byte[] Seal(byte[] key, string text)
    {
        using var output = new MemoryStream();
        using (var writer = new AtrbakStreamWriter(output, key, leaveOpen: true))
        {
            writer.Write(System.Text.Encoding.UTF8.GetBytes(text));
            writer.Complete();
        }

        return output.ToArray();
    }

    private static string Open(byte[] dataKey, byte[] body)
    {
        using var reader = new AtrbakStreamReader(new MemoryStream(body), SectionKey.Derive(dataKey, "dump"), body.Length - BackupFormatConstants.NoncePrefixBytes - BackupFormatConstants.TagSizeBytes);
        using var plain = new MemoryStream();
        reader.CopyTo(plain);
        return System.Text.Encoding.UTF8.GetString(plain.ToArray());
    }
}
