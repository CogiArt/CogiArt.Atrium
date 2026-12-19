// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

namespace Atrium.Tool.KeyHelper;

/// <summary>
/// The start of the key helper. Whatever the command line or the <c>atrium-keyhelper:</c> URL carries is ignored: the window decides from
/// the elevation and the registry alone.
/// </summary>
public static class KeyHelperLaunch
{
    public static KeyHelperView Start(string[] arguments, KeyHelperFlow flow)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        return flow.Inspect();
    }
}
