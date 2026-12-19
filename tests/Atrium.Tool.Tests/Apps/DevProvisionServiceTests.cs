// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Text.Json.Nodes;
using Atrium.Tool.Apps;
using Atrium.Tool.Cli;
using Atrium.Tool.Constants;
using Atrium.Tool.Logging;
using Atrium.Tool.Tests.Ensure;
using Atrium.Tool.Tests.Support;
using Microsoft.Extensions.Logging.Abstractions;
using Shouldly;

namespace Atrium.Tool.Tests.Apps;

[TestFixture]
public class DevProvisionServiceTests
{
    private const string SecretsId = "pennino-dev-1234";

    private string _root = null!;
    private string _project = null!;
    private string _secretsRoot = null!;
    private FakeCluster _cluster = null!;
    private FakePostgresAdmin _admin = null!;
    private string? _password;
    private string? _adminConnection;
    private object? _dataDirectory;
    private long _atriumRoles;

    [SetUp]
    public void SetUp()
    {
        _root = Directory.CreateTempSubdirectory().FullName;
        _project = Path.Combine(_root, "Pennino.Api.csproj");
        File.WriteAllText(_project, $"<Project Sdk=\"Microsoft.NET.Sdk.Web\"><PropertyGroup><UserSecretsId>{SecretsId}</UserSecretsId></PropertyGroup></Project>");
        _secretsRoot = Path.Combine(_root, "usersecrets");
        _cluster = new FakeCluster();
        _password = "dev-admin-password";
        _dataDirectory = Path.Combine(_root, "pgdata");
        _atriumRoles = 0;
        _admin = new FakePostgresAdmin
        {
            Answer = sql => sql.StartsWith("SHOW data_directory", StringComparison.Ordinal) ? _dataDirectory
                : sql.Contains("atrium\\_", StringComparison.Ordinal) ? _atriumRoles
                : _cluster.Answer(sql),
            OnExecute = _cluster.Execute,
        };
    }

    [TearDown]
    public void TearDown() => Directory.Delete(_root, true);

    [Test]
    public async Task Creates_role_and_database_and_writes_the_user_secret()
    {
        File.WriteAllText(Path.Combine(Directory.CreateDirectory(Path.Combine(_secretsRoot, SecretsId)).FullName, "secrets.json"), "{ \"Other:Key\": \"kept\" }");

        await Service().RunAsync(Options("Host=localhost;Port=5434"), CancellationToken.None);

        _cluster.Databases.ShouldContainKeyAndValue("pennino", "pennino");
        _admin.Statements.ShouldNotContain(sql => sql.Contains("atrium_backup", StringComparison.Ordinal));
        var secrets = JsonNode.Parse(File.ReadAllText(Path.Combine(_secretsRoot, SecretsId, "secrets.json")))!;
        secrets["Other:Key"]!.GetValue<string>().ShouldBe("kept");
        var connection = secrets["ConnectionStrings:Default"]!.GetValue<string>();
        connection.ShouldContain("Port=5434");
        connection.ShouldContain("Username=pennino");
        connection.ShouldContain("Password=");
        _adminConnection.ShouldNotBeNull().ShouldContain("Username=postgres");
        _adminConnection.ShouldContain("Password=dev-admin-password");
    }

    [TestCase("Host=localhost;Port=5434;Password=secret")]
    [TestCase("Host=localhost;Port=5434;PASSWORD=secret")]
    [TestCase("Host=localhost;Port=5434;Pwd=secret")]
    [TestCase("Host=localhost;Port=5434;Passfile=C:\\pgpass")]
    [TestCase("Host=localhost;Port=5434;Include Error Detail=true")]
    [TestCase("Host=a,b;Port=5434")]
    [TestCase("Port=5434")]
    public async Task Password_in_target_argument_exits_2(string target)
    {
        var failure = await Should.ThrowAsync<AtriumToolException>(() => Service().RunAsync(Options(target), CancellationToken.None));

        failure.Code.ShouldBe(AtriumExitCode.Usage);
        _admin.Statements.ShouldBeEmpty();
    }

    [Test]
    public async Task Missing_password_variable_exits_2()
    {
        _password = null;

        (await Should.ThrowAsync<AtriumToolException>(() => Service().RunAsync(Options("Host=localhost;Port=5434"), CancellationToken.None))).Code.ShouldBe(AtriumExitCode.Usage);
    }

    [Test]
    public async Task Atrium_marked_cluster_is_refused()
    {
        Directory.CreateDirectory((string)_dataDirectory!);
        File.WriteAllText(Path.Combine((string)_dataDirectory!, AtriumNames.ClusterMarkerFile), "{}");

        var failure = await Should.ThrowAsync<AtriumToolException>(() => Service().RunAsync(Options("Host=127.0.0.1;Port=5580"), CancellationToken.None));

        failure.Code.ShouldBe(AtriumExitCode.Error);
        _admin.Statements.ShouldAllBe(sql => sql.StartsWith("SELECT", StringComparison.Ordinal) || sql.StartsWith("SHOW", StringComparison.Ordinal));
        Directory.Exists(_secretsRoot).ShouldBeFalse();
    }

    [Test]
    public async Task Server_with_atrium_roles_is_refused_also_when_remote()
    {
        _atriumRoles = 2;

        var failure = await Should.ThrowAsync<AtriumToolException>(() => Service().RunAsync(Options("Host=db.example.test;Port=5432"), CancellationToken.None));

        failure.Code.ShouldBe(AtriumExitCode.Error);
        _cluster.Databases.ShouldBeEmpty();
    }

    [Test]
    public async Task Project_without_user_secrets_id_is_refused_before_any_change()
    {
        File.WriteAllText(_project, "<Project Sdk=\"Microsoft.NET.Sdk\"></Project>");

        await Should.ThrowAsync<AtriumToolException>(() => Service().RunAsync(Options("Host=localhost;Port=5434"), CancellationToken.None));

        _admin.Statements.ShouldBeEmpty();
    }

    [TestCase("<UserSecretsId>..</UserSecretsId>")]
    [TestCase("<UserSecretsId>../other</UserSecretsId>")]
    [TestCase("<UserSecretsId>.hidden</UserSecretsId>")]
    public async Task User_secrets_id_that_leaves_the_root_is_refused(string id)
    {
        File.WriteAllText(_project, $"<Project><PropertyGroup>{id}</PropertyGroup></Project>");

        await Should.ThrowAsync<AtriumToolException>(() => Service().RunAsync(Options("Host=localhost;Port=5434"), CancellationToken.None));

        _admin.Statements.ShouldBeEmpty();
    }

    [TestCase("[1, 2]")]
    [TestCase("{ broken")]
    public async Task Existing_secrets_that_are_no_json_object_are_refused_before_any_change(string content)
    {
        var file = Path.Combine(Directory.CreateDirectory(Path.Combine(_secretsRoot, SecretsId)).FullName, "secrets.json");
        File.WriteAllText(file, content);

        await Should.ThrowAsync<AtriumToolException>(() => Service().RunAsync(Options("Host=localhost;Port=5434"), CancellationToken.None));

        _admin.Statements.ShouldBeEmpty();
        File.ReadAllText(file).ShouldBe(content);
    }

    [Test]
    public async Task App_named_like_the_administrator_is_refused()
    {
        var failure = await Should.ThrowAsync<AtriumToolException>(() => Service().RunAsync(Options("Host=localhost;Port=5434;Username=pennino"), CancellationToken.None));

        failure.Code.ShouldBe(AtriumExitCode.Usage);
    }

    [Test]
    public async Task Remote_server_is_reached_with_tls_required()
    {
        await Service().RunAsync(Options("Host=db.example.test;Port=5432"), CancellationToken.None);

        _adminConnection.ShouldNotBeNull().ShouldContain("SSL Mode=Require");
    }

    [Test]
    public async Task Existing_role_not_created_by_dev_provision_is_refused_and_keeps_its_password()
    {
        _cluster.Roles["pennino"] = true;

        var failure = await Should.ThrowAsync<AtriumToolException>(() => Service().RunAsync(Options("Host=localhost;Port=5434"), CancellationToken.None));

        failure.Code.ShouldBe(AtriumExitCode.Error);
        _admin.Statements.ShouldAllBe(sql => sql.StartsWith("SELECT", StringComparison.Ordinal) || sql.StartsWith("SHOW", StringComparison.Ordinal));
        Directory.Exists(_secretsRoot).ShouldBeFalse();
    }

    [Test]
    public async Task Existing_database_not_created_by_dev_provision_is_refused()
    {
        _cluster.Databases["pennino"] = "postgres";

        await Should.ThrowAsync<AtriumToolException>(() => Service().RunAsync(Options("Host=localhost;Port=5434"), CancellationToken.None));

        _admin.Statements.ShouldAllBe(sql => sql.StartsWith("SELECT", StringComparison.Ordinal) || sql.StartsWith("SHOW", StringComparison.Ordinal));
    }

    [Test]
    public async Task Second_run_reuses_its_own_role_and_database_with_a_new_password()
    {
        await Service().RunAsync(Options("Host=localhost;Port=5434"), CancellationToken.None);
        var file = Path.Combine(_secretsRoot, SecretsId, "secrets.json");
        var first = File.ReadAllText(file);

        await Service().RunAsync(Options("Host=localhost;Port=5434"), CancellationToken.None);

        _cluster.Comments["pennino"].ShouldBe("atrium_dev_provision");
        File.ReadAllText(file).ShouldNotBe(first);
    }

    [Test]
    public async Task Registry_untouched()
    {
        await Service().RunAsync(Options("Host=localhost;Port=5434"), CancellationToken.None);

        Directory.EnumerateFileSystemEntries(_root, "atrium.json", SearchOption.AllDirectories).ShouldBeEmpty();
        Directory.EnumerateDirectories(_root).Select(Path.GetFileName).ShouldBe(["usersecrets"]);
    }

    private DevProvisionOptions Options(string target) => new(AppId.Parse("pennino"), target, _project);

    private DevProvisionService Service() => new(
        connection =>
        {
            _adminConnection = connection;
            return _admin;
        },
        () => _password,
        _secretsRoot,
        new SecretRedactor(),
        NullLogger<DevProvisionService>.Instance);
}
