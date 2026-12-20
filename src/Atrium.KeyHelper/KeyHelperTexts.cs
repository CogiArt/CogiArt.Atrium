// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

namespace Atrium.KeyHelper;

/// <summary>
/// The English texts of the window.
/// </summary>
internal static class KeyHelperTexts
{
    internal const string Title = "Atrium recovery key";
    internal const string NotElevated = "This window needs administrator rights. Nothing was created.";
    internal const string NotInstalled = "Atrium is not installed on this computer. Nothing was created.";
    internal const string AlreadyConfirmed = "A recovery key already exists (fingerprint {0}). To replace it, run in an administrator terminal: atrium rotate-recovery-key";
    internal const string ReadyToCreate = "Atrium has no recovery key yet. Without it a backup cannot be restored on another computer. Atrium does not store the key and shows it only once.";
    internal const string Create = "Create recovery key";
    internal const string KeyShown = "Write the key down or print it and keep it safe. Then type its last group below to confirm:";
    internal const string Confirm = "Confirm";
    internal const string Done = "The recovery key is saved. {0}";
    internal const string NotConfirmed = "That is not the last group. Check what you wrote down and try again.";
    internal const string TimedOut = "The key was removed from the screen because the window was idle. Nothing was saved; create the key again when you are ready to write it down.";
    internal const string Failed = "The key could not be saved: {0}";
    internal const string Close = "Close";
}
