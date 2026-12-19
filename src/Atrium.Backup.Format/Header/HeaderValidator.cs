// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Backup.Format.Constants;
using Atrium.Backup.Format.Stream;

namespace Atrium.Backup.Format.Header;

/// <summary>
/// Checks a parsed header as untrusted input: format version and chunk size, every list present and small, known kinds only, section sizes
/// in range, and the rule that the certificate key is wrapped by the machine key and the recovery key only, never by an app key.
/// Anything else is an invalid file (<see cref="InvalidDataException"/>), never a null reference or a crypto exception later.
/// </summary>
public static class HeaderValidator
{
    private const int Sha256HexLength = 64;
    private static readonly string[] SectionKinds = ["dump", "counts", "keyring", "certificate"];
    private static readonly string[] SectionKeys = ["data", "certificate"];

    public static BackupHeader Validate(BackupHeader? header)
    {
        if (header is null || header.FormatVersion != BackupFormatConstants.HeaderFormatVersion || header.ChunkSizeBytes != BackupFormatConstants.ChunkSizeBytes)
        {
            throw Invalid("it has an unknown format version or chunk size");
        }

        if (string.IsNullOrEmpty(header.App) || header.DataKey?.Wraps is null || header.Sections is null)
        {
            throw Invalid("a required part is missing");
        }

        CheckWraps(header.DataKey, [WrapKinds.Machine, WrapKinds.Recovery, WrapKinds.App]);
        if (header.CertificateKey is { } certificate)
        {
            CheckWraps(certificate, [WrapKinds.Machine, WrapKinds.Recovery]);
        }

        if (header.Sections.Count is 0 or > BackupFormatConstants.MaxSections)
        {
            throw Invalid("it lists an unreasonable number of sections");
        }

        foreach (var section in header.Sections)
        {
            if (section is null || !SectionKinds.Contains(section.Kind) || !SectionKeys.Contains(section.Key) || section.PlaintextSha256 is not { Length: Sha256HexLength })
            {
                throw Invalid("a section is not valid");
            }

            if ((section.Kind == "certificate") != (section.Key == "certificate") || (section.Key == "certificate" && header.CertificateKey is null))
            {
                throw Invalid("a section is paired with the wrong key");
            }

            SectionLayout.Require(section.PlaintextBytes);
        }

        if (header.Sections.Select(section => section.Kind).Distinct().Count() != header.Sections.Count)
        {
            throw Invalid("two sections have the same kind");
        }

        return header;
    }

    private static void CheckWraps(KeyWraps keys, string[] allowedKinds)
    {
        if (keys.Wraps is null || keys.Wraps.Count is 0 or > BackupFormatConstants.MaxWraps)
        {
            throw Invalid("it lists an unreasonable number of key wraps");
        }

        foreach (var wrap in keys.Wraps)
        {
            if (wrap is null || !allowedKinds.Contains(wrap.Kind) || string.IsNullOrEmpty(wrap.KeyId) || string.IsNullOrEmpty(wrap.WrappedKey)
                || (wrap.Kind == WrapKinds.Recovery) != (wrap.EphemeralPublicKey is not null))
            {
                throw Invalid("a key wrap is not valid or not allowed for this key");
            }
        }
    }

    private static InvalidDataException Invalid(string reason) => new("The backup header is not valid: " + reason + ".");
}
