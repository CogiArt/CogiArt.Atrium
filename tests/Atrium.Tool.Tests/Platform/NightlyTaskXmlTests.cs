// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Xml.Linq;
using Atrium.Tool.Platform.Windows;
using Shouldly;

namespace Atrium.Tool.Tests.Platform;

[TestFixture]
public class NightlyTaskXmlTests
{
    private static readonly XNamespace Ns = "http://schemas.microsoft.com/windows/2004/02/mit/task";

    [Test]
    public void Task_runs_as_system_at_0230_with_random_delay_catch_up_and_no_double_run()
    {
        var task = XDocument.Parse(NightlyTaskXml.Build(@"C:\Program Files\Atrium & Co\tool\atrium.exe")).Root!;

        task.Descendants(Ns + "UserId").Single().Value.ShouldBe("S-1-5-18");
        task.Descendants(Ns + "StartBoundary").Single().Value.ShouldEndWith("T02:30:00");
        task.Descendants(Ns + "RandomDelay").Single().Value.ShouldBe("PT30M");
        task.Descendants(Ns + "StartWhenAvailable").Single().Value.ShouldBe("true");
        task.Descendants(Ns + "MultipleInstancesPolicy").Single().Value.ShouldBe("IgnoreNew");
        task.Descendants(Ns + "Command").Single().Value.ShouldBe(@"C:\Program Files\Atrium & Co\tool\atrium.exe");
        task.Descendants(Ns + "Arguments").Single().Value.ShouldBe("backup --all --reason nightly");
    }
}
