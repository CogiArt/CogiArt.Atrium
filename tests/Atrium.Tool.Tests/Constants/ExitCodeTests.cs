// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Cli;
using Atrium.Tool.Constants;
using Shouldly;

namespace Atrium.Tool.Tests.Constants;

[TestFixture]
public class ExitCodeTests
{
    private const string Message = "Port 5580 is held by another process.";

    [TestCase(AtriumExitCode.Ok, 0)]
    [TestCase(AtriumExitCode.Error, 1)]
    [TestCase(AtriumExitCode.Usage, 2)]
    [TestCase(AtriumExitCode.LockTimeout, 3)]
    [TestCase(AtriumExitCode.AppsRegistered, 4)]
    [TestCase(AtriumExitCode.NewerAtrium, 5)]
    [TestCase(AtriumExitCode.LegacyDistill, 6)]
    [TestCase(AtriumExitCode.PortProblem, 7)]
    [TestCase(AtriumExitCode.Unhealthy, 8)]
    [TestCase(AtriumExitCode.RecoveryKeyMismatch, 9)]
    [TestCase(AtriumExitCode.RestoreVerificationFailed, 10)]
    [TestCase(AtriumExitCode.ModelsNotInstalled, 11)]
    [TestCase(AtriumExitCode.RecoveryKeyMissing, 12)]
    [TestCase(AtriumExitCode.AtriumTooOld, 13)]
    public void Exit_codes_match_spec(AtriumExitCode code, int expected)
    {
        ((int)code).ShouldBe(expected);
    }

    [Test]
    public void Exit_codes_are_the_spec_codes_plus_atrium_too_old()
    {
        Enum.GetValues<AtriumExitCode>().Length.ShouldBe(14);
    }

    [Test]
    public void Tool_exception_carries_code_and_message()
    {
        var exception = new AtriumToolException(AtriumExitCode.PortProblem, Message);

        exception.Code.ShouldBe(AtriumExitCode.PortProblem);
        exception.Message.ShouldBe(Message);
    }

    [Test]
    public void Reserved_identifiers_cover_sign_in_admin_backup_and_postgres_defaults()
    {
        new[] { "atrium_signin", "atrium_admin", "atrium_backup", "postgres", "public", "template0", "template1", "all", "none", "nul" }
            .ShouldBeSubsetOf(ReservedNames.Identifiers);
        ReservedNames.IdentifierPrefixes.ShouldBe(["pg_", "atrium"], ignoreOrder: true);
    }
}
