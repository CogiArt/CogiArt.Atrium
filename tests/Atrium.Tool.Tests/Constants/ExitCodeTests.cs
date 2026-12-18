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
    public void Exit_codes_match_spec(AtriumExitCode code, int expected)
    {
        ((int)code).ShouldBe(expected);
    }

    [Test]
    public void Spec_defines_exactly_eleven_exit_codes()
    {
        Enum.GetValues<AtriumExitCode>().Length.ShouldBe(11);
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

    [Test]
    public void Required_speech_models_are_parakeet_and_ribbon_int8()
    {
        AtriumNames.RequiredSpeechModels.ShouldBe(["parakeet-tdt-0.6b-v3-int8", "ribbon-1-int8"]);
    }
}
