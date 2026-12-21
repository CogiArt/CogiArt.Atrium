// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Cli;
using Atrium.Tool.Constants;
using Atrium.Tool.Ensure;
using Atrium.Tool.Legacy;
using Shouldly;

namespace Atrium.Tool.Tests.Linux;

[TestFixture]
public class LinuxLegacyAuditusTests
{
    private sealed class Detector(bool present) : ILegacyAuditusDetector
    {
        public bool IsPresent() => present;
    }

    [Test]
    public void The_Auditus_setup_is_stopped_with_exit_6_while_the_old_structure_is_present()
    {
        var refusal = Should.Throw<AtriumToolException>(() =>
            LegacyAuditusGuard.Refuse(new EnsureOptions(string.Empty, null, "auditus", false), new Detector(true)));

        refusal.Code.ShouldBe(AtriumExitCode.LegacyAuditus);
    }

    [TestCase("auditus", true, true)]
    [TestCase("dictor", false, true)]
    [TestCase(null, false, true)]
    [TestCase("auditus", false, false)]
    public void Other_apps_the_allow_flag_and_a_clean_server_pass(string? hint, bool allow, bool present) =>
        Should.NotThrow(() => LegacyAuditusGuard.Refuse(new EnsureOptions(string.Empty, null, hint, allow), new Detector(present)));
}
