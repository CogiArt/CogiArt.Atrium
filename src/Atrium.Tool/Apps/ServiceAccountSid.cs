// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Buffers.Binary;
using System.Globalization;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using Atrium.Tool.Cli;
using Atrium.Tool.Constants;

namespace Atrium.Tool.Apps;

/// <summary>
/// Turns the <c>--service-account</c> argument into a SID: a SID is taken as it is; <c>NT SERVICE\&lt;name&gt;</c> gets the virtual
/// service SID Windows derives from the name (S-1-5-80 followed by the SHA-1 of the upper-case name, as <c>sc showsid</c> shows it), so
/// it works before the app's service exists; any other name is looked up (exit 1 when unknown).
/// </summary>
public static class ServiceAccountSid
{
    private const string ServicePrefix = @"NT SERVICE\";
    private const string ServiceSidPrefix = "S-1-5-80";
    private const int SubAuthorityBytes = 4;

    [SupportedOSPlatform("windows")]
    public static string Resolve(string account)
    {
        if (ServiceSid.IsSid(account))
        {
            return account;
        }

        if (account.StartsWith(ServicePrefix, StringComparison.OrdinalIgnoreCase) && account.Length > ServicePrefix.Length)
        {
            return VirtualServiceSid(account[ServicePrefix.Length..]);
        }

        try
        {
            return new NTAccount(account).Translate(typeof(SecurityIdentifier)).Value;
        }
        catch (IdentityNotMappedException)
        {
            throw new AtriumToolException(AtriumExitCode.Error, $"The service account '{account}' is not known on this computer.");
        }
    }

    public static string VirtualServiceSid(string serviceName)
    {
        var hash = SHA1.HashData(Encoding.Unicode.GetBytes(serviceName.ToUpperInvariant()));
        var parts = Enumerable.Range(0, hash.Length / SubAuthorityBytes)
            .Select(index => BinaryPrimitives.ReadUInt32LittleEndian(hash.AsSpan(index * SubAuthorityBytes, SubAuthorityBytes)).ToString(CultureInfo.InvariantCulture));
        return ServiceSidPrefix + "-" + string.Join('-', parts);
    }
}
