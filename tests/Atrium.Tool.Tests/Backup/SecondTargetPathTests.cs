// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Backup;
using Shouldly;

namespace Atrium.Tool.Tests.Backup;

[TestFixture]
public class SecondTargetPathTests
{
    [TestCase(@"D:\Backups", true)]
    [TestCase(@"D:/Backups/Atrium", true)]
    [TestCase(@"\\nas\backups", true)]
    [TestCase(@"\\nas\backups\atrium", true)]
    [TestCase("/mnt/backup", true)]
    [TestCase(@"backups", false)]
    [TestCase(@"..\backups", false)]
    [TestCase(@"D:\Backups\..\Other", false)]
    [TestCase(@"\\?\C:\Backups", false)]
    [TestCase(@"\\.\PhysicalDrive0", false)]
    [TestCase(@"\\nas", false)]
    [TestCase("D:", false)]
    [TestCase("", false)]
    public void Only_drive_folders_shares_and_unix_paths_are_accepted(string path, bool expected)
    {
        SecondTargetPath.IsAcceptable(path).ShouldBe(expected);
    }
}
