// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Cli;
using Atrium.Tool.Constants;
using Atrium.Tool.Postgres;
using Shouldly;

namespace Atrium.Tool.Tests.Postgres;

[TestFixture]
public class ClusterMarkerTests
{
    private static readonly Guid Ours = Guid.Parse("6f1c2a0e-3b7d-4c55-9a1e-2d8f4b6c7e90");
    private static readonly DateTimeOffset Created = new(2026, 12, 18, 21, 0, 0, TimeSpan.Zero);

    private string _dataDir = null!;

    [SetUp]
    public void SetUp() => _dataDir = Path.Combine(Directory.CreateTempSubdirectory().FullName, "19");

    [TearDown]
    public void TearDown() => Directory.Delete(Path.GetDirectoryName(_dataDir)!, true);

    [Test]
    public void Missing_data_dir_is_a_new_cluster()
    {
        ClusterMarker.CheckOwnership(_dataDir, Ours).ShouldBeNull();
    }

    [Test]
    public void Empty_data_dir_is_a_new_cluster()
    {
        Directory.CreateDirectory(_dataDir);

        ClusterMarker.CheckOwnership(_dataDir, Ours).ShouldBeNull();
    }

    [Test]
    public void Own_marker_is_returned()
    {
        Directory.CreateDirectory(_dataDir);
        new ClusterMarker(Ours, 19, Created).Write(_dataDir);

        ClusterMarker.CheckOwnership(_dataDir, Ours).ShouldBe(new ClusterMarker(Ours, 19, Created));
    }

    [Test]
    public void Marker_with_other_install_id_is_refused()
    {
        Directory.CreateDirectory(_dataDir);
        new ClusterMarker(Guid.NewGuid(), 19, Created).Write(_dataDir);

        var failure = Should.Throw<AtriumToolException>(() => ClusterMarker.CheckOwnership(_dataDir, Ours));

        failure.Code.ShouldBe(AtriumExitCode.Error);
        failure.Message.ShouldContain(_dataDir);
    }

    [Test]
    public void Cluster_without_marker_is_refused()
    {
        Directory.CreateDirectory(_dataDir);
        File.WriteAllText(Path.Combine(_dataDir, "PG_VERSION"), "19");

        Should.Throw<AtriumToolException>(() => ClusterMarker.CheckOwnership(_dataDir, Ours)).Code.ShouldBe(AtriumExitCode.Error);
    }

    [Test]
    public void Corrupt_marker_is_refused()
    {
        Directory.CreateDirectory(_dataDir);
        File.WriteAllText(Path.Combine(_dataDir, AtriumNames.ClusterMarkerFile), "{ broken");

        Should.Throw<AtriumToolException>(() => ClusterMarker.CheckOwnership(_dataDir, Ours)).Code.ShouldBe(AtriumExitCode.Error);
    }
}
