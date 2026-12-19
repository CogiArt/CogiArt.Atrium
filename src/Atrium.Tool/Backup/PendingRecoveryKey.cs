// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Backup.Format.Recovery;
using Atrium.Tool.Registry;

namespace Atrium.Tool.Backup;

/// <summary>
/// A generated recovery key that is not saved yet: the text to show once, and the check that the person typed the last group back.
/// Disposing zeroes the private key.
/// </summary>
/// <param name="registry">Registry as read when the key was generated.</param>
/// <param name="pair">The new key pair.</param>
/// <param name="text">The key as shown to the person.</param>
public sealed class PendingRecoveryKey(AtriumRegistry registry, RecoveryKeyPair pair, string text) : IDisposable
{
    public AtriumRegistry Registry { get; } = registry;

    public RecoveryKeyPair Pair { get; } = pair;

    public string Text { get; } = text;

    public string LastGroup { get; } = text[(text.LastIndexOf(RecoveryKeyText.Separator) + 1)..];

    public bool ReplacesKey => Registry.Backup.RecoveryKey.State == RecoveryKeyState.Confirmed;

    public bool Matches(string typed) => string.Equals(typed.Trim(), LastGroup, StringComparison.OrdinalIgnoreCase);

    public void Dispose() => Pair.Dispose();
}
