// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Text;

namespace Atrium.Tool.Backup;

/// <summary>
/// What a recovery key change did to the existing backups.
/// </summary>
/// <param name="Rewrapped">Files that now open with the new key.</param>
/// <param name="NotRewrapped">Files this computer could not re-wrap.</param>
/// <param name="Fingerprint">Fingerprint of the new key (not secret).</param>
public sealed record RotationReport(IReadOnlyList<string> Rewrapped, IReadOnlyList<string> NotRewrapped, string Fingerprint)
{
    public string Describe()
    {
        var text = new StringBuilder();
        text.AppendLine($"Recovery key {Fingerprint} is active. {Rewrapped.Count} backup(s) now open with it.");
        if (NotRewrapped.Count > 0)
        {
            text.AppendLine($"{NotRewrapped.Count} backup(s) could not be re-wrapped and still need the previous key: {string.Join(", ", NotRewrapped)}.");
        }

        text.AppendLine("Copies of backups made earlier (NAS, other disks) keep the old wrap and still need the OLD key.");
        text.AppendLine("Backups whose machine key is gone (another computer, a reinstalled Windows) cannot be re-wrapped.");
        text.Append("If the recovery key and this computer are both lost, the data is lost.");
        return text.ToString();
    }
}
