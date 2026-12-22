// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Globalization;
using Atrium.Tool.Cli;
using Atrium.Tool.Constants;

namespace Atrium.Tool.Platform.Docker;

/// <summary>
/// Owner and mode of a file or folder as they were, so a refused run can put them back.
/// </summary>
/// <param name="Owner">Numeric owner and group.</param>
/// <param name="Mode">Permission bits including setuid, setgid and sticky.</param>
public sealed record UnixOwnership(UnixAccount Owner, UnixFileMode Mode)
{
    private const int FieldCount = 3;
    private const int UidField = 0;
    private const int GidField = 1;
    private const int ModeField = 2;
    private const int OctalBase = 8;
    private const char FirstDigit = '0';
    private const int AllModeBits = 0xFFF;

    public static UnixOwnership Parse(string statOutput)
    {
        var fields = statOutput.Trim().Split(' ');
        if (fields.Length == FieldCount
            && uint.TryParse(fields[UidField], NumberStyles.None, CultureInfo.InvariantCulture, out var uid)
            && uint.TryParse(fields[GidField], NumberStyles.None, CultureInfo.InvariantCulture, out var gid)
            && fields[ModeField].Length > 0 && fields[ModeField].All(digit => digit >= FirstDigit && digit < FirstDigit + OctalBase)
            && Convert.ToInt32(fields[ModeField], OctalBase) is var mode && mode <= AllModeBits)
        {
            return new UnixOwnership(new UnixAccount(uid, gid), (UnixFileMode)mode);
        }

        throw new AtriumToolException(AtriumExitCode.Error, "The owner and mode of the secrets folder could not be read. Nothing was changed.");
    }
}
