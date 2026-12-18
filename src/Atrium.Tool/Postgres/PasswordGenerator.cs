// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Buffers.Text;
using System.Security.Cryptography;
using Atrium.Tool.Constants;
using Atrium.Tool.Logging;

namespace Atrium.Tool.Postgres;

/// <summary>
/// New random password of 32 bytes in base64url (43 characters, no padding), registered with the redactor before it is returned so
/// no log line can carry it.
/// </summary>
public static class PasswordGenerator
{
    public static string New(SecretRedactor redactor)
    {
        var password = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(AtriumDefaults.PasswordBytes));
        redactor.Register(password);
        return password;
    }
}
