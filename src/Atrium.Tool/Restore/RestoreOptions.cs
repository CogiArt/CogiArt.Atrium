// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Apps;

namespace Atrium.Tool.Restore;

/// <summary>
/// Arguments of <c>atrium restore</c>.
/// </summary>
/// <param name="App">The registered app whose database is replaced.</param>
/// <param name="BackupFile">Path of the .atrbak file.</param>
/// <param name="RecoveryKeyPrompt">Ask for the recovery key (new computer); the key is typed in, never an argument.</param>
public sealed record RestoreOptions(AppId App, string BackupFile, bool RecoveryKeyPrompt, bool ConfirmAppMade = false);
