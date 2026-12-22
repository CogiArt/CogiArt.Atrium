// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Text;
using System.Text.Json.Nodes;
using Atrium.Tool.Cli;
using Atrium.Tool.Constants;
using Atrium.Tool.Registry;
using Atrium.Tool.Tests.Schema;
using Atrium.Tool.Tests.Support;
using Microsoft.Extensions.Logging;
using Shouldly;

namespace Atrium.Tool.Tests.Registry;

[TestFixture]
public class RegistryStoreTests
{
    private string _directory = null!;
    private TestLog _log = null!;
    private RegistryStore _store = null!;

    private string MainFile => Path.Combine(_directory, AtriumNames.RegistryFile);

    private string BakFile => Path.Combine(_directory, AtriumNames.RegistryBackupFile);

    [SetUp]
    public void SetUp()
    {
        _directory = Directory.CreateTempSubdirectory().FullName;
        _log = new TestLog();
        _store = new RegistryStore(_directory, _log.For<RegistryStore>());
    }

    [TearDown]
    public void TearDown()
    {
        _log.Dispose();
        Directory.Delete(_directory, true);
    }

    [Test]
    public void Read_returns_null_when_no_file_exists()
    {
        _store.Read().ShouldBeNull();
    }

    [Test]
    public void Write_then_read_round_trips_full_sample()
    {
        var sample = RegistryJson.Parse(File.ReadAllText(SchemaFiles.SamplePath(SchemaFiles.RegistryFull)));

        _store.Write(sample);

        _store.Read().ShouldBeEquivalentTo(sample);
    }

    [Test]
    public void Null_shell_is_omitted_from_the_written_json()
    {
        var sample = RegistryJson.Parse(File.ReadAllText(SchemaFiles.SamplePath(SchemaFiles.RegistryFull)));
        sample = sample with { Apps = sample.Apps.Select(app => app with { Shell = null }).ToList() };

        _store.Write(sample);

        File.ReadAllText(MainFile).ShouldNotContain("shell");
    }

    [Test]
    public void Entry_without_shell_reads_with_null_shell()
    {
        var node = JsonNode.Parse(File.ReadAllText(SchemaFiles.SamplePath(SchemaFiles.RegistryFull)))!;
        node["apps"]![0]!.AsObject().Remove("shell");
        File.WriteAllText(MainFile, node.ToJsonString());

        var read = _store.Read()!;

        read.Apps[0].Shell.ShouldBeNull();
        read.Apps[1].Shell.ShouldNotBeNull();
    }

    [Test]
    public void Shell_is_written_with_its_members()
    {
        _store.Write(RegistryJson.Parse(File.ReadAllText(SchemaFiles.SamplePath(SchemaFiles.RegistryFull))));

        var app = JsonNode.Parse(File.ReadAllText(MainFile))!["apps"]![0]!["shell"]!;

        app["origin"]!.GetValue<string>().ShouldBe("http://127.0.0.1:5601/");
        app["name"]!.GetValue<string>().ShouldBe("Dictor");
        app["roleKey"]!.GetValue<string>().ShouldBe("dictor");
    }
    [TestCase(SchemaFiles.RegistryFull)]
    [TestCase(SchemaFiles.RegistryEmpty)]
    public void Written_file_validates_against_the_schema(string sampleName)
    {
        _store.Write(RegistryJson.Parse(File.ReadAllText(SchemaFiles.SamplePath(sampleName))));

        var result = SchemaFiles.Evaluate(SchemaFiles.Registry, JsonNode.Parse(File.ReadAllText(MainFile))!);

        result.IsValid.ShouldBeTrue();
    }

    [Test]
    public void Write_keeps_previous_version_as_bak()
    {
        _store.Write(Sample());
        var previous = File.ReadAllText(MainFile);

        _store.Write(Sample() with { AtriumVersion = "1.0.1" });

        File.ReadAllText(BakFile).ShouldBe(previous);
        _store.Read()!.AtriumVersion.ShouldBe("1.0.1");
    }

    [Test]
    public void Write_leaves_no_partial_file()
    {
        _store.Write(Sample());
        _store.Write(Sample());

        File.Exists(Path.Combine(_directory, AtriumNames.RegistryPartialFile)).ShouldBeFalse();
    }

    [Test]
    public void Read_falls_back_to_bak_when_main_file_is_truncated()
    {
        _store.Write(Sample());
        _store.Write(Sample() with { AtriumVersion = "1.0.1" });
        var text = File.ReadAllText(MainFile);
        File.WriteAllText(MainFile, text[..(text.Length / 2)]);

        var registry = _store.Read();

        registry!.AtriumVersion.ShouldBe("1.0.0");
        _log.Sink.Records.ShouldContain(record => record.Level == LogLevel.Warning && record.Message.Contains(BakFile));
    }

    [Test]
    public void Read_throws_error_exit_1_when_main_and_bak_are_corrupt()
    {
        File.WriteAllText(MainFile, "{\"schemaVersion\": 1, ");
        File.WriteAllText(BakFile, "not json");

        var failure = Should.Throw<AtriumToolException>(() => _store.Read());

        failure.Code.ShouldBe(AtriumExitCode.Error);
        failure.Message.ShouldContain(MainFile);
        failure.Message.ShouldContain(BakFile);
    }

    [Test]
    public void Read_treats_missing_required_property_as_corrupt()
    {
        var node = JsonNode.Parse(File.ReadAllText(SchemaFiles.SamplePath(SchemaFiles.RegistryEmpty)))!.AsObject();
        node.Remove("postgres");
        File.WriteAllText(MainFile, node.ToJsonString());

        Should.Throw<AtriumToolException>(() => _store.Read()).Code.ShouldBe(AtriumExitCode.Error);
    }

    [Test]
    public void Write_refuses_when_file_on_disk_has_higher_schema_version()
    {
        const string newer = "{\"schemaVersion\": 2, \"future\": true}";
        File.WriteAllText(MainFile, newer);

        var failure = Should.Throw<AtriumToolException>(() => _store.Write(Sample()));

        failure.Code.ShouldBe(AtriumExitCode.NewerAtrium);
        File.ReadAllText(MainFile).ShouldBe(newer);
    }

    [Test]
    public void Read_of_higher_schema_version_exits_5()
    {
        File.WriteAllText(MainFile, "{\"schemaVersion\": 2}");

        Should.Throw<AtriumToolException>(() => _store.Read()).Code.ShouldBe(AtriumExitCode.NewerAtrium);
    }

    [Test]
    public void Written_json_contains_no_property_named_password_or_key_material()
    {
        _store.Write(RegistryJson.Parse(File.ReadAllText(SchemaFiles.SamplePath(SchemaFiles.RegistryFull))));

        var names = PropertyNames(JsonNode.Parse(File.ReadAllText(MainFile))!).ToList();

        names.ShouldNotBeEmpty();
        names.ShouldAllBe(name => !name.Contains("password", StringComparison.OrdinalIgnoreCase)
            || name == "keyringCertPasswordFile");
        names.ShouldAllBe(name => !name.Contains("secret", StringComparison.OrdinalIgnoreCase));
        names.Where(name => name.Contains("key", StringComparison.OrdinalIgnoreCase))
            .ShouldBeSubsetOf(["publicKey", "recoveryKey", "keyringDir", "keyringCertFile", "keyringCertPasswordFile", "roleKey"]);
    }

    [TestCase("\"2\"")]
    [TestCase("null")]
    [TestCase("1.5")]
    public void Non_integer_schema_version_falls_back_to_bak(string version)
    {
        _store.Write(Sample());
        _store.Write(Sample());
        File.WriteAllText(MainFile, File.ReadAllText(MainFile).Replace("\"schemaVersion\": 1", "\"schemaVersion\": " + version));

        _store.Read().ShouldNotBeNull();
        _store.LastReadFromBackup.ShouldBeTrue();
    }

    [Test]
    public void Main_missing_with_bak_present_reads_bak()
    {
        _store.Write(Sample());
        _store.Write(Sample() with { AtriumVersion = "1.0.1" });
        File.Delete(MainFile);

        _store.Read()!.AtriumVersion.ShouldBe("1.0.0");
        _store.LastReadFromBackup.ShouldBeTrue();
    }

    [Test]
    public void Normal_read_is_not_from_backup()
    {
        _store.Write(Sample());

        _store.Read();

        _store.LastReadFromBackup.ShouldBeFalse();
    }

    [Test]
    public void Stale_partial_file_is_replaced()
    {
        File.WriteAllText(Path.Combine(_directory, AtriumNames.RegistryPartialFile), "stale");

        _store.Write(Sample());

        _store.Read()!.AtriumVersion.ShouldBe("1.0.0");
        File.Exists(Path.Combine(_directory, AtriumNames.RegistryPartialFile)).ShouldBeFalse();
    }

    [Test]
    public void Write_over_a_corrupt_main_keeps_the_good_bak_and_moves_the_corrupt_file_aside()
    {
        _store.Write(Sample());
        _store.Write(Sample() with { AtriumVersion = "1.0.1" });
        var goodBak = File.ReadAllText(BakFile);
        File.WriteAllText(MainFile, "{ corrupt");

        _store.Write(Sample() with { AtriumVersion = "1.0.2" });

        File.ReadAllText(BakFile).ShouldBe(goodBak);
        _store.Read()!.AtriumVersion.ShouldBe("1.0.2");
        Directory.EnumerateFiles(_directory, AtriumNames.RegistryFile + ".corrupt-*").ShouldHaveSingleItem();
    }

    [Test]
    public void Write_refuses_when_bak_has_higher_schema_version()
    {
        File.WriteAllText(MainFile, "{ corrupt");
        File.WriteAllText(BakFile, "{\"schemaVersion\": 2}");

        Should.Throw<AtriumToolException>(() => _store.Write(Sample())).Code.ShouldBe(AtriumExitCode.NewerAtrium);
        File.ReadAllText(BakFile).ShouldBe("{\"schemaVersion\": 2}");
    }

    [TestCase("id", "..\\x")]
    [TestCase("database", "Dictor")]
    [TestCase("role", "all")]
    [TestCase("sttClient", "a;b")]
    public void Registry_with_an_invalid_app_name_is_treated_as_corrupt(string property, string value)
    {
        var node = JsonNode.Parse(File.ReadAllText(SchemaFiles.SamplePath(SchemaFiles.RegistryFull)))!;
        node["apps"]![0]![property] = value;
        File.WriteAllText(MainFile, node.ToJsonString());

        Should.Throw<AtriumToolException>(() => _store.Read()).Code.ShouldBe(AtriumExitCode.Error);
    }

    [TestCase("port", 80)]
    [TestCase("port", 70000)]
    public void Registry_with_an_invalid_port_is_treated_as_corrupt(string property, int value)
    {
        var node = JsonNode.Parse(File.ReadAllText(SchemaFiles.SamplePath(SchemaFiles.RegistryFull)))!;
        node["postgres"]![property] = value;
        File.WriteAllText(MainFile, node.ToJsonString());

        Should.Throw<AtriumToolException>(() => _store.Read()).Code.ShouldBe(AtriumExitCode.Error);
    }

    [Test]
    public void Registry_with_a_relative_data_dir_is_treated_as_corrupt()
    {
        var node = JsonNode.Parse(File.ReadAllText(SchemaFiles.SamplePath(SchemaFiles.RegistryFull)))!;
        node["postgres"]!["dataDir"] = "pgdata";
        File.WriteAllText(MainFile, node.ToJsonString());

        Should.Throw<AtriumToolException>(() => _store.Read()).Code.ShouldBe(AtriumExitCode.Error);
    }

    [Test]
    public void Registry_with_a_byte_order_mark_is_read()
    {
        File.WriteAllText(MainFile, File.ReadAllText(SchemaFiles.SamplePath(SchemaFiles.RegistryEmpty)), new UTF8Encoding(true));

        _store.Read().ShouldBeEquivalentTo(Sample());
    }

    [Test]
    public void Write_calls_the_file_hook_on_the_main_file()
    {
        var hooked = new List<string>();
        var store = new RegistryStore(_directory, _log.For<RegistryStore>(), hooked.Add);

        store.Write(Sample());

        hooked.ShouldBe([MainFile]);
    }

    [Test]
    public void Partial_file_that_is_a_symbolic_link_is_refused()
    {
        var target = Path.Combine(_directory, "elsewhere.txt");
        File.WriteAllText(target, "keep");
        try
        {
            File.CreateSymbolicLink(Path.Combine(_directory, AtriumNames.RegistryPartialFile), target);
        }
        catch (Exception failure) when (failure is UnauthorizedAccessException or IOException)
        {
            Assert.Ignore("This account may not create symbolic links.");
        }

        Should.Throw<AtriumToolException>(() => _store.Write(Sample())).Code.ShouldBe(AtriumExitCode.Error);
        File.ReadAllText(target).ShouldBe("keep");
    }

    private static AtriumRegistry Sample() => RegistryJson.Parse(File.ReadAllText(SchemaFiles.SamplePath(SchemaFiles.RegistryEmpty)));

    private static IEnumerable<string> PropertyNames(JsonNode node) => node switch
    {
        JsonObject obj => obj.SelectMany(pair => pair.Value is null ? [pair.Key] : PropertyNames(pair.Value).Prepend(pair.Key)),
        JsonArray array => array.Where(item => item is not null).SelectMany(item => PropertyNames(item!)),
        _ => [],
    };
}
