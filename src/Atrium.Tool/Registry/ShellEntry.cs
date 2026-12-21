// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

namespace Atrium.Tool.Registry;

/// <summary>
/// Where the client shell finds an app's UI; recorded only, the tool never evaluates it.
/// </summary>
/// <param name="Origin">Loopback origin of the app's UI (http, 127.0.0.1 or localhost, explicit port, trailing slash).</param>
/// <param name="Name">Display name of the app in the shell.</param>
/// <param name="RoleKey">Role key the shell uses for the app.</param>
public sealed record ShellEntry(string Origin, string? Name = null, string? RoleKey = null);