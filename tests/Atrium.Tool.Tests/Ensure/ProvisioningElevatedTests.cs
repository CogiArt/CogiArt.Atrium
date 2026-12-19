// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Diagnostics;
using System.Runtime.Versioning;
using System.Text.Json.Nodes;
using Atrium.Tool.Constants;
using Atrium.Tool.Platform.Windows;
using Atrium.Tool.Postgres;
using Atrium.Tool.Secrets;
using Atrium.Tool.Tests.Support;
using Shouldly;

namespace Atrium.Tool.Tests.Ensure;

[TestFixture]
[Category(ElevatedTestGate.Category)]
[SupportedOSPlatform("windows")]
[NonParallelizable]
public class ProvisioningElevatedTests
{
    private const string PayloadVariable = "ATRIUM_IT_PAYLOAD";
    private const string ServicesKey = @"SYSTEM\CurrentControlSet\Services\";
    private const string ArpKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\Atrium";
    private static readonly string[] FakeForeignServices = ["KlacksPostgres", "KlacksStt", "KlacksDistillPostgres"];

    private string _payload = null!;
    private string _root = null!;
    private readonly Dictionary<string, string> _foreignBefore = [];

    [OneTimeSetUp]
    public void OneTimeSetUp()
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Ignore("Windows ensure.");
        }

        ElevatedTestGate.Require();
        _payload = Environment.GetEnvironmentVariable(PayloadVariable) ?? throw new InvalidOperationException("ATRIUM_IT_PAYLOAD is missing.");
        Directory.CreateDirectory(ElevatedTestGate.Root);
        _root = Path.Combine(ElevatedTestGate.Root, "ensure");
        foreach (var name in FakeForeignServices)
        {
            Sc("create", name, "binPath=", @"C:\Windows\System32\cmd.exe /c exit 0", "start=", "demand", "DisplayName=", name + " fake").ShouldBe(0);
            _foreignBefore[name] = ServiceSnapshot(name);
        }
    }

    [OneTimeTearDown]
    public void OneTimeTearDown()
    {
        if (!OperatingSystem.IsWindows() || _root is null)
        {
            return;
        }

        foreach (var name in FakeForeignServices)
        {
            Sc("delete", name);
        }
    }

    [Test]
    [Order(1)]
    public void Distill_setup_beside_the_old_structure_exits_6_and_changes_nothing()
    {
        var (code, _) = Atrium("ensure", "--payload", _payload, "--app-hint", "distill", "--language", "de");

        code.ShouldBe((int)AtriumExitCode.LegacyDistill);
        File.Exists(Path.Combine(_root, AtriumNames.RegistryFile)).ShouldBeFalse();
        ServiceSnapshot(AtriumNames.PostgresService).ShouldBeEmpty();
    }

    [Test]
    [Order(2)]
    public async Task Ensure_installs_postgres_that_answers_select_1()
    {
        var (code, output) = Atrium("ensure", "--payload", _payload, "--app-hint", "distill", "--allow-legacy-distill", "--language", "de");

        code.ShouldBe(0, output);
        output.ShouldContain("installed Atrium");
        var registry = JsonNode.Parse(File.ReadAllText(Path.Combine(_root, AtriumNames.RegistryFile)))!;
        Schema.SchemaFiles.Evaluate(Schema.SchemaFiles.Registry, registry).IsValid.ShouldBeTrue();
        var port = registry["postgres"]!["port"]!.GetValue<int>();
        port.ShouldBeInRange(AtriumDefaults.PostgresFirstPort, AtriumDefaults.PostgresFirstPort + AtriumDefaults.PostgresPortSearchWidth - 1);
        (await Admin(port).ScalarAsync("SELECT 1", CancellationToken.None)).ShouldBe(1);
        (await Admin(port).ScalarAsync("SELECT rolbypassrls FROM pg_roles WHERE rolname = 'atrium_backup'", CancellationToken.None)).ShouldBe(true);
        ServiceValue(AtriumNames.PostgresService, "DisplayName").ShouldBe("Atrium Datenbank");
        ServiceValue(AtriumNames.PostgresService, "ObjectName").ShouldBe(@"NT AUTHORITY\NetworkService");
        using var arp = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(ArpKey)!;
        arp.GetValue("NoModify").ShouldBe(1);
        arp.GetValue("NoRepair").ShouldBe(1);
        arp.GetValue("DisplayName").ShouldBe("Atrium");
        ForeignServicesUnchanged();
        ClusterFilesBelongToAdministrators();
    }

    [Test]
    [Order(6)]
    public void Older_payload_changes_nothing()
    {
        var older = Path.Combine(ElevatedTestGate.Root, "payload-older");
        CopyFolder(_payload, older);
        var manifestPath = Path.Combine(older, "payload.json");
        var manifest = JsonNode.Parse(File.ReadAllText(manifestPath))!;
        manifest["atriumVersion"] = "0.0.1";
        File.WriteAllText(manifestPath, manifest.ToJsonString());
        var registryBefore = File.ReadAllText(Path.Combine(_root, AtriumNames.RegistryFile));

        var (code, output) = Atrium("ensure", "--payload", older);

        code.ShouldBe(0, output);
        output.ShouldContain("kept newer Atrium");
        File.ReadAllText(Path.Combine(_root, AtriumNames.RegistryFile)).ShouldBe(registryBefore);
        Directory.Exists(Path.Combine(_root + "-program", "versions", "0.0.1")).ShouldBeFalse();
    }

    [Test]
    [Order(7)]
    public void Two_processes_run_one_after_the_other()
    {
        var folder = Path.Combine(ElevatedTestGate.Root, "lock-probe");
        Directory.CreateDirectory(folder);
        var records = new[] { Path.Combine(folder, "a.txt"), Path.Combine(folder, "b.txt") };
        var processes = records.Select(record => StartAtrium("dev-lock-probe", "--hold-ms", "1500", "--record", record)).ToList();
        foreach (var process in processes)
        {
            process.WaitForExit(TimeSpan.FromMinutes(2)).ShouldBeTrue();
            process.ExitCode.ShouldBe(0, process.StandardError.ReadToEnd());
            process.Dispose();
        }

        var intervals = records.Select(record =>
        {
            var lines = File.ReadAllLines(record);
            return (Start: long.Parse(lines[0]["start ".Length..], System.Globalization.CultureInfo.InvariantCulture),
                End: long.Parse(lines[1]["end ".Length..], System.Globalization.CultureInfo.InvariantCulture));
        }).OrderBy(interval => interval.Start).ToList();
        TestContext.Out.WriteLine($"lock intervals: {intervals[0]} {intervals[1]}");
        intervals[1].Start.ShouldBeGreaterThanOrEqualTo(intervals[0].End);
    }

    [Test]
    [Order(8)]
    public async Task Rebuilt_payload_of_the_same_version_replaces_the_program_files_and_postgres_runs()
    {
        var rebuilt = Path.Combine(ElevatedTestGate.Root, "payload-rebuilt");
        CopyFolder(_payload, rebuilt);
        const string changed = "pgsql/share/postgresql.conf.sample";
        var changedPath = Path.Combine(rebuilt, changed.Replace('/', Path.DirectorySeparatorChar));
        File.AppendAllText(changedPath, "\n# rebuilt\n");
        var manifestPath = Path.Combine(rebuilt, "payload.json");
        var manifest = JsonNode.Parse(File.ReadAllText(manifestPath))!;
        manifest["files"]!.AsArray().Single(file => file!["path"]!.GetValue<string>() == changed)!["sha256"] =
            Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(changedPath)));
        File.WriteAllText(manifestPath, manifest.ToJsonString());
        var versionsRoot = Path.Combine(_root + "-program", "versions");
        var installed = Path.Combine(versionsRoot, manifest["atriumVersion"]!.GetValue<string>(), changed.Replace('/', Path.DirectorySeparatorChar));

        var (code, output) = Atrium("ensure", "--payload", rebuilt);

        code.ShouldBe(0, output);
        output.ShouldContain("repaired Atrium");
        File.ReadAllText(installed).ShouldEndWith("# rebuilt\n");
        Directory.GetDirectories(versionsRoot).Select(Path.GetFileName).ShouldAllBe(name => !name!.StartsWith('.'));
        var registry = JsonNode.Parse(File.ReadAllText(Path.Combine(_root, AtriumNames.RegistryFile)))!;
        (await Admin(registry["postgres"]!["port"]!.GetValue<int>()).ScalarAsync("SELECT 1", CancellationToken.None)).ShouldBe(1);
        ForeignServicesUnchanged();
    }

    private Process StartAtrium(params string[] args)
    {
        var start = new ProcessStartInfo(Path.Combine(_payload, "tool", "atrium.exe"))
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        foreach (var arg in args)
        {
            start.ArgumentList.Add(arg);
        }

        start.Environment["ATRIUM_IT_ROOT"] = _root;
        return Process.Start(start)!;
    }

    private void ClusterFilesBelongToAdministrators()
    {
        var dataDir = Path.Combine(_root, AtriumPaths.PgDataFolder, "19");
        var label = MandatoryLabel.Get(dataDir);
        TestContext.Out.WriteLine($"label of {dataDir}: {label}");
        label.ShouldContain("NW");
        label.ShouldContain(";HI)");
        var me = System.Security.Principal.WindowsIdentity.GetCurrent().User!;
        foreach (var file in new[] { "PG_VERSION", "postgresql.conf", "postgresql.auto.conf", "pg_hba.conf", Path.Combine("global", "pg_control") })
        {
            var security = new FileInfo(Path.Combine(dataDir, file)).GetAccessControl();
            security.GetOwner(typeof(System.Security.Principal.SecurityIdentifier))!.Value.ShouldBe(WellKnownSids.Administrators, file);
            security.GetAccessRules(true, true, typeof(System.Security.Principal.SecurityIdentifier))
                .Cast<System.Security.AccessControl.FileSystemAccessRule>()
                .ShouldAllBe(rule => rule.IdentityReference != me, file);
            security.AreAccessRulesProtected.ShouldBeFalse(file);
        }
    }

    private static void CopyFolder(string source, string target)
    {
        foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
        {
            var destination = Path.Combine(target, Path.GetRelativePath(source, file));
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            File.Copy(file, destination);
        }
    }

    [Test]
    [Order(3)]
    public async Task Second_ensure_repairs_keeps_port_and_names()
    {
        var registryBefore = JsonNode.Parse(File.ReadAllText(Path.Combine(_root, AtriumNames.RegistryFile)))!;
        var marker = File.ReadAllText(Path.Combine(_root, AtriumPaths.PgDataFolder, "19", AtriumNames.ClusterMarkerFile));

        var (code, output) = Atrium("ensure", "--payload", _payload, "--language", "fr");

        code.ShouldBe(0, output);
        output.ShouldContain("repaired Atrium");
        var registry = JsonNode.Parse(File.ReadAllText(Path.Combine(_root, AtriumNames.RegistryFile)))!;
        registry["installId"]!.GetValue<string>().ShouldBe(registryBefore["installId"]!.GetValue<string>());
        var port = registry["postgres"]!["port"]!.GetValue<int>();
        port.ShouldBe(registryBefore["postgres"]!["port"]!.GetValue<int>());
        File.ReadAllText(Path.Combine(_root, AtriumPaths.PgDataFolder, "19", AtriumNames.ClusterMarkerFile)).ShouldBe(marker);
        ServiceValue(AtriumNames.PostgresService, "DisplayName").ShouldBe("Atrium Datenbank");
        (await Admin(port).ScalarAsync("SELECT 1", CancellationToken.None)).ShouldBe(1);
        ForeignServicesUnchanged();
    }

    [Test]
    [Order(4)]
    public void Public_status_works_without_elevation_and_full_status_needs_it()
    {
        var (publicCode, publicOutput) = AtriumAsBasicUser("status", "--public", "--json");
        var (fullCode, fullOutput) = AtriumAsBasicUser("status");

        publicCode.ShouldBe(0, publicOutput);
        var report = JsonNode.Parse(publicOutput)!;
        report["postgres"]!["state"]!.GetValue<string>().ShouldBe("healthy");
        report["installId"].ShouldBeNull();
        publicOutput.ShouldNotContain(_root.Replace("\\", "\\\\", StringComparison.Ordinal), Case.Insensitive);
        fullCode.ShouldBe((int)AtriumExitCode.Error, fullOutput);
        fullOutput.ShouldContain("administrator rights");
    }

    [Test]
    [Order(5)]
    public void Elevated_status_shows_install_id()
    {
        var (code, output) = Atrium("status", "--json");

        code.ShouldBe(0, output);
        JsonNode.Parse(output)!["installId"].ShouldNotBeNull();
    }

    private (int Code, string Output) AtriumAsBasicUser(params string[] args)
    {
        var folder = Path.Combine(ElevatedTestGate.Root + "-basic", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        var outputFile = Path.Combine(folder, "out.txt");
        var codeFile = Path.Combine(folder, "code.txt");
        var tool = Path.Combine(_payload, "tool", "atrium.exe");
        var script = Path.Combine(folder, "run.cmd");
        File.WriteAllLines(script,
        [
            "@echo off",
            $"set ATRIUM_IT_ROOT={_root}",
            $"\"{tool}\" {string.Join(' ', args)} > \"{outputFile}\" 2>&1",
            $"echo %errorlevel% > \"{codeFile}.tmp\"",
            $"move /y \"{codeFile}.tmp\" \"{codeFile}\" > nul",
        ]);
        var start = new ProcessStartInfo("runas.exe") { UseShellExecute = false };
        start.ArgumentList.Add("/trustlevel:0x20000");
        start.ArgumentList.Add($"cmd /c {script}");
        using (var runas = Process.Start(start)!)
        {
            runas.WaitForExit();
            runas.ExitCode.ShouldBe(0, "runas /trustlevel failed");
        }

        var deadline = DateTime.UtcNow.AddMinutes(1);
        while (!File.Exists(codeFile))
        {
            DateTime.UtcNow.ShouldBeLessThan(deadline, "the basic-user process did not finish");
            Thread.Sleep(200);
        }

        var output = File.ReadAllText(outputFile);
        var code = int.Parse(File.ReadAllText(codeFile).Trim(), System.Globalization.CultureInfo.InvariantCulture);
        TestContext.Out.WriteLine($"basic user: atrium {string.Join(' ', args)} -> {code}\n{output}");
        return (code, output);
    }

    private void ForeignServicesUnchanged()
    {
        foreach (var name in FakeForeignServices)
        {
            ServiceSnapshot(name).ShouldBe(_foreignBefore[name]);
        }
    }

    private NpgsqlPostgresAdmin Admin(int port) =>
        new(port, SecretFile.Read(Path.Combine(_root, AtriumPaths.AdminFolder, AtriumPaths.PgSuperuserFile)));

    private (int Code, string Output) Atrium(params string[] args)
    {
        var start = new ProcessStartInfo(Path.Combine(_payload, "tool", "atrium.exe"))
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        foreach (var arg in args)
        {
            start.ArgumentList.Add(arg);
        }

        start.Environment["ATRIUM_IT_ROOT"] = _root;
        using var process = Process.Start(start)!;
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        process.WaitForExit();
        var output = stdout.Result + stderr.Result;
        TestContext.Out.WriteLine($"atrium {string.Join(' ', args)} -> {process.ExitCode}\n{output}");
        return (process.ExitCode, output);
    }

    private static int Sc(params string[] args)
    {
        var start = new ProcessStartInfo("sc.exe") { UseShellExecute = false, RedirectStandardOutput = true };
        foreach (var arg in args)
        {
            start.ArgumentList.Add(arg);
        }

        using var process = Process.Start(start)!;
        process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        return process.ExitCode;
    }

    private static string ServiceSnapshot(string name)
    {
        using var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(ServicesKey + name);
        return key is null
            ? string.Empty
            : string.Join('|', key.GetValueNames().Order(StringComparer.Ordinal).Select(value => value + "=" + Format(key.GetValue(value))));
    }

    private static string Format(object? value) => value is string[] lines ? string.Join(';', lines) : Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty;

    private static object? ServiceValue(string name, string value)
    {
        using var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(ServicesKey + name);
        return key?.GetValue(value);
    }
}
