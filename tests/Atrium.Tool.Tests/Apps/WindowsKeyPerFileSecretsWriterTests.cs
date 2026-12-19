// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Diagnostics;
using Atrium.Tool.Apps;
using Atrium.Tool.Cli;
using Atrium.Tool.Constants;
using Atrium.Tool.Paths;
using Atrium.Tool.Registry;
using Atrium.Tool.Tests.Support;
using Shouldly;

namespace Atrium.Tool.Tests.Apps;

[TestFixture]
[Platform("Win")]
public class WindowsKeyPerFileSecretsWriterTests
{
    private const string ServiceSid = "S-1-5-80-1234";

    private string _root = null!;
    private WindowsAtriumLayout _layout = null!;
    private FakeAclWriter _acl = null!;
    private string _target = null!;

    [SetUp]
    public void SetUp()
    {
        _root = Directory.CreateTempSubdirectory().FullName;
        _layout = new WindowsAtriumLayout(Path.Combine(_root, "data"), Path.Combine(_root, "program"));
        _acl = new FakeAclWriter();
        _target = Path.Combine(_root, "pennino", "secrets");
        Directory.CreateDirectory(Path.GetDirectoryName(_target)!);
    }

    [TearDown]
    public void TearDown()
    {
        foreach (var entry in new DirectoryInfo(_root).EnumerateDirectories("*", SearchOption.AllDirectories)
            .Where(entry => entry.Attributes.HasFlag(FileAttributes.ReparsePoint)))
        {
            entry.Delete();
        }

        Directory.Delete(_root, true);
    }

    [Test]
    public void Writes_each_value_as_its_own_file_with_the_service_sid_as_the_only_reader()
    {
        Writer().Write(_target, ServiceSid, Values());

        File.ReadAllText(Path.Combine(_target, SecretNames.RegistryPath)).ShouldBe(@"C:\ProgramData\Atrium\atrium.json");
        File.ReadAllBytes(Path.Combine(_target, SecretNames.BackupKey)).Take(3).ShouldNotBe(new byte[] { 0xEF, 0xBB, 0xBF });
        Directory.GetFiles(_target).Select(Path.GetFileName).Order().ShouldBe([SecretNames.BackupKey, SecretNames.RegistryPath]);
        foreach (var (_, spec) in _acl.Calls)
        {
            spec.FullControlSids.ShouldBe([WellKnownSids.LocalSystem, WellKnownSids.Administrators]);
            spec.ModifySids.ShouldBeEmpty();
            spec.ReadSids.ShouldBe([ServiceSid]);
            spec.OwnerSid.ShouldBe(WellKnownSids.Administrators);
        }
        _acl.Calls.Select(call => call.Path).ShouldBe([_target, Path.Combine(_target, SecretNames.BackupKey), Path.Combine(_target, SecretNames.RegistryPath)], ignoreOrder: true);
        _acl.Calls[0].Path.ShouldBe(_target);
    }

    [Test]
    public void Existing_files_not_written_in_this_run_are_kept()
    {
        Directory.CreateDirectory(_target);
        File.WriteAllText(Path.Combine(_target, SecretNames.ConnectionString), "kept");
        File.WriteAllText(Path.Combine(_target, "Security__KeyRingCertificatePassword"), "app's own");

        Writer().Write(_target, ServiceSid, Values());

        File.ReadAllText(Path.Combine(_target, SecretNames.ConnectionString)).ShouldBe("kept");
        File.ReadAllText(Path.Combine(_target, "Security__KeyRingCertificatePassword")).ShouldBe("app's own");
    }

    [Test]
    public void Unknown_secret_name_is_refused()
    {
        Should.Throw<ArgumentException>(() => Writer().Write(_target, ServiceSid, new Dictionary<string, string> { ["Logging__LogLevel"] = "x" }));
    }

    [Test]
    public void Failing_write_does_not_carry_the_value_in_its_message()
    {
        Directory.CreateDirectory(Path.Combine(_target, SecretNames.BackupKey));

        var failure = Should.Throw<Exception>(() => Writer().Write(_target, ServiceSid, Values()));

        failure.ToString().ShouldNotContain("c2VjcmV0LWtleQ==");
        Directory.GetFiles(_target, "*.partial").ShouldBeEmpty();
    }

    [Test]
    public void Connection_string_can_be_found_and_removed_before_a_rotation()
    {
        Directory.CreateDirectory(_target);
        Writer().HasConnectionString(_target).ShouldBeFalse();
        File.WriteAllText(Path.Combine(_target, SecretNames.ConnectionString), "old");

        Writer().HasConnectionString(_target).ShouldBeTrue();
        Writer().DeleteConnectionString(_target);

        Writer().HasConnectionString(_target).ShouldBeFalse();
    }

    [Test]
    [Platform("Win")]
    public void Reparse_point_target_exits_1()
    {
        var elsewhere = Directory.CreateDirectory(Path.Combine(_root, "elsewhere")).FullName;
        Junction(_target, elsewhere);

        Should.Throw<AtriumToolException>(() => Writer().Validate(_target, AppId.Parse("pennino"), [])).Code.ShouldBe(AtriumExitCode.Error);

        Directory.GetFiles(elsewhere).ShouldBeEmpty();
        _acl.Calls.ShouldBeEmpty();
    }

    [Test]
    public void Folder_writable_by_users_exits_1()
    {
        Directory.CreateDirectory(_target);
        File.WriteAllText(Path.Combine(_target, "Logging__LogLevel__Default"), "planted");
        _acl.Loose = path => path == _target;

        Should.Throw<AtriumToolException>(() => Writer().Validate(_target, AppId.Parse("pennino"), [])).Code.ShouldBe(AtriumExitCode.Error);

        Directory.GetFiles(_target).Select(Path.GetFileName).ShouldBe(["Logging__LogLevel__Default"]);
        _acl.Calls.ShouldBeEmpty();
    }

    [TestCase(@"regista\secrets")]
    [TestCase(@"regista\secrets\inner")]
    [TestCase("regista")]
    [TestCase(@"REGISTA\Secrets")]
    [TestCase(@"regista\keyring")]
    public void Folder_belonging_to_other_registered_app_exits_1(string relative)
    {
        var target = Path.Combine(_root, relative);
        var regista = Entry("regista") with
        {
            CredentialsDir = Path.Combine(_root, "regista", "secrets"),
            KeyringDir = Path.Combine(_root, "regista", "keyring"),
        };

        Should.Throw<AtriumToolException>(() => Writer().Validate(target, AppId.Parse("pennino"), [regista])).Code.ShouldBe(AtriumExitCode.Error);

        _acl.Calls.ShouldBeEmpty();
    }

    [Test]
    public void File_planted_with_loose_rights_in_an_otherwise_tight_folder_exits_1()
    {
        Directory.CreateDirectory(_target);
        var planted = Path.Combine(_target, "Logging__LogLevel__Default");
        File.WriteAllText(planted, "planted");
        _acl.Loose = path => path == planted;

        Should.Throw<AtriumToolException>(() => Writer().Validate(_target, AppId.Parse("pennino"), []));
        Should.Throw<AtriumToolException>(() => Writer().Write(_target, ServiceSid, Values()));

        _acl.Calls.ShouldBeEmpty();
    }

    [Test]
    public void Folder_planted_after_the_validation_is_refused_by_write()
    {
        Writer().Validate(_target, AppId.Parse("pennino"), []);
        Directory.CreateDirectory(_target);
        _acl.Loose = path => path == _target;

        Should.Throw<AtriumToolException>(() => Writer().Write(_target, ServiceSid, Values()));

        _acl.Calls.ShouldBeEmpty();
    }

    [Test]
    public void Replaceable_parent_exits_1()
    {
        _acl.ReplaceableParent = path => path == _target;

        Should.Throw<AtriumToolException>(() => Writer().Validate(_target, AppId.Parse("pennino"), []));
    }

    [Test]
    public void Existing_file_or_short_name_target_exits_1()
    {
        File.WriteAllText(Path.Combine(_root, "pennino", "file"), "x");

        Should.Throw<AtriumToolException>(() => Writer().Validate(Path.Combine(_root, "pennino", "file"), AppId.Parse("pennino"), []));
        Should.Throw<AtriumToolException>(() => Writer().Validate(Path.Combine(_root, "PENNIN~1", "secrets"), AppId.Parse("pennino"), []));
        Should.Throw<AtriumToolException>(() => Writer().Validate(Path.Combine(_root, "pennino", "secrets:stream"), AppId.Parse("pennino"), []));
    }

    [Test]
    public void Own_key_ring_folder_is_not_a_secrets_target()
    {
        var pennino = Entry("pennino") with { KeyringDir = Path.Combine(_root, "pennino", "keyring") };

        Should.Throw<AtriumToolException>(() => Writer().Validate(Path.Combine(_root, "pennino", "keyring"), AppId.Parse("pennino"), [pennino]));
    }

    [Test]
    public void Folder_of_another_app_known_only_by_its_key_ring_password_file_exits_1()
    {
        var distill = Entry("distill") with { KeyringCertPasswordFile = Path.Combine(_root, "distill", "secrets", "keyring-password") };

        Should.Throw<AtriumToolException>(() => Writer().Validate(Path.Combine(_root, "distill", "secrets"), AppId.Parse("pennino"), [distill]));
    }

    [TestCase(@"data\pennino")]
    [TestCase(@"program\secrets")]
    [TestCase("data")]
    public void Folder_inside_atrium_own_folders_exits_1(string relative)
    {
        Should.Throw<AtriumToolException>(() => Writer().Validate(Path.Combine(_root, relative), AppId.Parse("pennino"), []));
    }

    [Test]
    public void Own_registered_folder_and_a_sibling_name_pass()
    {
        var pennino = Entry("pennino") with { CredentialsDir = _target };
        var regista = Entry("regista") with { CredentialsDir = Path.Combine(_root, "regista", "secrets") };
        var sibling = Path.Combine(_root, "regista", "secrets-pennino");

        Should.NotThrow(() => Writer().Validate(_target, AppId.Parse("pennino"), [pennino, regista]));
        Should.NotThrow(() => Writer().Validate(sibling, AppId.Parse("pennino"), [regista]));
    }

    private static void Junction(string link, string target)
    {
        using var process = Process.Start(new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{link}\" \"{target}\"") { UseShellExecute = false, CreateNoWindow = true })!;
        process.WaitForExit();
        process.ExitCode.ShouldBe(0);
    }

    private static Dictionary<string, string> Values() => new()
    {
        [SecretNames.BackupKey] = "c2VjcmV0LWtleQ==",
        [SecretNames.RegistryPath] = @"C:\ProgramData\Atrium\atrium.json",
    };

    private static AppEntry Entry(string id) =>
        new(id, null, "1.0.0", id, id, "Klacks" + id, @"NT SERVICE\Klacks" + id, id, [], DateTimeOffset.UnixEpoch, "1.0.0");

    private WindowsKeyPerFileSecretsWriter Writer() => new(_layout, _acl);
}
