// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Runtime.Versioning;
using System.Security.Cryptography;
using Atrium.Tool.Cli;
using Atrium.Tool.Constants;

namespace Atrium.Tool.Apps;

/// <summary>
/// Windows protection of app keys at rest: DPAPI with the machine scope and a fixed Atrium entropy. It makes a copied key file useless
/// on another machine or in a file backup; on this machine any process that can read the file can unwrap it, so the admin folder ACL
/// (SYSTEM and Administrators only) is the actual barrier. A user scope is not possible because the tool runs both elevated
/// interactively and as the SYSTEM nightly task.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class DpapiMachineProtector : IKeyProtector
{
    private const string EntropyText = "Atrium app key v1";
    private static readonly byte[] Entropy = System.Text.Encoding.ASCII.GetBytes(EntropyText);

    public byte[] Protect(byte[] plain) => ProtectedData.Protect(plain, Entropy, DataProtectionScope.LocalMachine);

    public byte[] Unprotect(byte[] protectedBytes)
    {
        try
        {
            return ProtectedData.Unprotect(protectedBytes, Entropy, DataProtectionScope.LocalMachine);
        }
        catch (CryptographicException failure)
        {
            throw new AtriumToolException(AtriumExitCode.Error, $"An app key could not be unwrapped on this machine ({failure.Message}).");
        }
    }
}
