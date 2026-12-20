// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Text.RegularExpressions;
using Atrium.Tool.Cli;
using Atrium.Tool.Constants;
using Atrium.Tool.Locking;
using Atrium.Tool.Logging;
using Atrium.Tool.Paths;
using Atrium.Tool.Postgres;
using Atrium.Tool.Registry;
using Atrium.Tool.Secrets;
using Atrium.Tool.Speech;
using Microsoft.Extensions.Logging;

namespace Atrium.Tool.Apps;

/// <summary>
/// <c>atrium register-app</c>, under the provisioning lock: checks the arguments, the key ring folders and the secrets target before
/// anything changes, then re-attaches the newest retained database of the app if there is one, provisions the role and database, keeps or
/// creates the app's backup key and backup folders, renders pg_hba for all apps, writes the app's secrets and finally the registry entry.
/// A second run for a registered app is a repair and keeps its entry; its database cannot change there. A new password is set when the
/// app is not registered yet, its connection string is missing or a rotation is asked for; the old connection string is deleted before
/// the rotation, so a crash in between leaves "missing" and the next run rotates again instead of keeping a file with a stale password.
/// </summary>
/// <param name="layout">Folders of this installation.</param>
/// <param name="provisioningLock">Serialises all provisioning on this machine.</param>
/// <param name="store">The registry.</param>
/// <param name="adminFactory">Superuser connection for a port and password.</param>
/// <param name="secrets">Writes the app's credentials (key-per-file on Windows).</param>
/// <param name="keys">Escrow of the app backup keys.</param>
/// <param name="acl">Sets the ACLs of the app's backup folders.</param>
/// <param name="resolveServiceSid">Turns the service account argument into a SID.</param>
/// <param name="redactor">Receives every secret before it can reach a log.</param>
/// <param name="time">Clock for the registration time.</param>
/// <param name="logger">Progress log.</param>
public sealed partial class RegisterAppService(
    AtriumLayout layout,
    IProvisioningLock provisioningLock,
    IRegistryStore store,
    Func<int, string, IPostgresAdmin> adminFactory,
    SecretsWriter secrets,
    AppKeyStore keys,
    IAclWriter acl,
    Func<string, string> resolveServiceSid,
    SecretRedactor redactor,
    TimeProvider time,
    ILogger<RegisterAppService> logger)
{
    private const string DefaultAppVersion = "0.0.0";
    private const int MaxTextLength = 256;

    public async Task<AppCredentials> RunAsync(RegisterAppOptions options, CancellationToken cancellationToken)
    {
        using var held = provisioningLock.Acquire(TimeSpan.FromMinutes(AtriumDefaults.LockWaitMinutes));
        var registry = store.Read();
        if (registry is null || registry.Removed)
        {
            throw new AtriumToolException(AtriumExitCode.Error, "Atrium is not installed on this computer; run atrium ensure first. Nothing was changed.");
        }

        AtriumMinVersion.Require(options.AtriumMinVersion, registry.AtriumVersion);
        var app = options.App;
        var database = options.Database ?? DatabaseName.From(app);
        var existing = registry.Apps.FirstOrDefault(entry => string.Equals(entry.Id, app.Value, StringComparison.Ordinal));
        CheckArguments(options, existing, database);
        if (registry.Stt is not null && !SpeechClientFile.IsValidName(app.Value))
        {
            throw new AtriumToolException(
                AtriumExitCode.Usage,
                $"The app id '{app.Value}' cannot use the speech service: it allows only a lowercase letter followed by letters or digits (no '_'). Nothing was changed.");
        }

        var serviceSid = RequireServiceSid(options.ServiceAccount);
        CheckKeyringFolders(options, registry);
        secrets.Validate(options.SecretsOut, app, registry.Apps);
        var target = Path.GetFullPath(options.SecretsOut);

        var password = SecretFile.Read(Path.Combine(layout.Admin, AtriumPaths.PgSuperuserFile));
        redactor.Register(password);
        var admin = adminFactory(registry.Postgres.Port, password);
        var retained = existing is null ? await ReattachAsync(admin, registry, app, database, cancellationToken).ConfigureAwait(false) : null;
        var provisioner = new AppProvisioner(admin, redactor);
        var credentials = await provisioner.EnsureAsync(app, database, PrepareRotation(options, existing, target), cancellationToken).ConfigureAwait(false);
        var key = keys.GetOrCreate(app);
        AppBackupFolders.Ensure(layout, app, serviceSid, acl);
        var apps = registry.Apps.Where(other => other != existing).Append(Entry(options, database, target, existing, registry)).ToList();
        await provisioner.ApplyAccessAsync(
            registry.Postgres.DataDir,
            apps.Select(other => new AppDatabase(DatabaseName.Parse(other.Database), other.Role)).ToList(),
            cancellationToken).ConfigureAwait(false);
        var values = new Dictionary<string, string>(
            AppSecrets.BuildAndRegister(registry.Postgres.Port, credentials, key, layout.RegistryFile, redactor), StringComparer.Ordinal);
        if (registry.Stt is { } stt)
        {
            AddSpeech(values, app, stt, target, newClient: existing is null);
        }

        secrets.Write(target, serviceSid, values);
        store.Write(registry with
        {
            Apps = apps,
            Retained = retained is null ? registry.Retained : registry.Retained.Where(other => other != retained).ToList(),
        });
        logger.LogInformation("Registered app {App}: {Credentials}, {Kind}.", app.Value, credentials, existing is null ? "new" : "repaired");
        return credentials;
    }

    private void AddSpeech(Dictionary<string, string> values, AppId app, SttSection stt, string target, bool newClient)
    {
        var clients = new SpeechClientFile(layout, acl);
        var current = !newClient && Directory.Exists(target) ? secrets.Read(target, SecretNames.SpeechApiKey) : null;
        if (current is not null)
        {
            redactor.Register(current);
        }

        if (current is null || !clients.Matches(app.Value, current))
        {
            var speechKey = PasswordGenerator.New(redactor);
            clients.Set(app.Value, SpeechClientFile.Hash(speechKey));
            values[SecretNames.SpeechApiKey] = speechKey;
        }

        values[SecretNames.SpeechLocalSttUrl] = stt.Url;
    }

    private string RequireServiceSid(string account)
    {
        try
        {
            return ServiceSid.Require(resolveServiceSid(account));
        }
        catch (ArgumentException refused)
        {
            throw new AtriumToolException(AtriumExitCode.Usage, refused.Message);
        }
    }

    private bool PrepareRotation(RegisterAppOptions options, AppEntry? existing, string target)
    {
        var hasConnectionString = Directory.Exists(target) && secrets.HasConnectionString(target);
        var newPassword = existing is null || options.RotatePassword || !hasConnectionString;
        if (newPassword && hasConnectionString)
        {
            secrets.DeleteConnectionString(target);
        }

        return newPassword;
    }

    private static void CheckArguments(RegisterAppOptions options, AppEntry? existing, DatabaseName database)
    {
        if (existing is not null && !string.Equals(existing.Database, database.Value, StringComparison.Ordinal))
        {
            throw new AtriumToolException(
                AtriumExitCode.Error,
                $"'{options.App.Value}' is registered with the database '{existing.Database}'; its database cannot change. Nothing was changed.");
        }

        var badModel = options.Models?.FirstOrDefault(model => !SpeechModelCatalog.IsKnown(model));
        var badText = new[] { options.ServiceAccount, options.ServiceName }.FirstOrDefault(text => text.Length > MaxTextLength || text.Any(char.IsControl));
        var badPath = new[] { options.KeyringDir, options.KeyringCertFile, options.KeyringCertPasswordFile, options.SecretsOut }
            .OfType<string>()
            .FirstOrDefault(path => !PathGuard.IsLocalAbsolute(path));
        var problem = badModel is not null ? $"'{badModel}' is not a model of the speech service."
            : badText is not null ? "The service account and service name must be plain text of at most 256 characters."
            : options.AppVersion is { } version && !AppVersion().IsMatch(version) ? $"'{version}' is not a version (major.minor.patch)."
            : !ServiceName().IsMatch(options.ServiceName) ? $"'{options.ServiceName}' is not a service name."
            : badPath is not null ? $"'{badPath}' is not an absolute local path."
            : null;
        if (problem is not null)
        {
            throw new AtriumToolException(AtriumExitCode.Usage, problem);
        }
    }

    private void CheckKeyringFolders(RegisterAppOptions options, AtriumRegistry registry)
    {
        var reserved = AppFolders.ForeignTo(options.App, registry.Apps, layout).ToList();
        var keyringFolders = new[] { options.KeyringDir, AppFolders.ParentOf(options.KeyringCertFile) }.OfType<string>();
        var clash = keyringFolders
            .Select(folder => (Folder: folder, Clash: FolderOverlap.FirstClash(folder, reserved.Append(options.SecretsOut))))
            .Concat(new[] { AppFolders.ParentOf(options.KeyringCertPasswordFile) }.OfType<string>()
                .Select(folder => (Folder: folder, Clash: FolderOverlap.FirstClash(folder, reserved))))
            .FirstOrDefault(pair => pair.Clash is not null);
        if (clash.Clash is not null)
        {
            throw new AtriumToolException(AtriumExitCode.Error, $"The key ring folder '{clash.Folder}' overlaps '{clash.Clash}'. Nothing was changed.");
        }
    }

    private async Task<RetainedEntry?> ReattachAsync(IPostgresAdmin admin, AtriumRegistry registry, AppId app, DatabaseName database, CancellationToken cancellationToken)
    {
        var retained = registry.Retained
            .Where(entry => string.Equals(entry.App, app.Value, StringComparison.Ordinal))
            .MaxBy(entry => entry.Since);
        if (retained is null)
        {
            return null;
        }

        var retainedOwner = await admin.ScalarAsync(AppSqlBuilder.DatabaseOwner(retained.Database), cancellationToken).ConfigureAwait(false) as string;
        var targetOwner = await admin.ScalarAsync(AppSqlBuilder.DatabaseOwner(database.Value), cancellationToken).ConfigureAwait(false) as string;
        var problem = !string.Equals(retained.Role, app.Value, StringComparison.Ordinal) ? $"the retained entry names the role '{retained.Role}'"
            : retainedOwner is not null && !string.Equals(retainedOwner, app.Value, StringComparison.Ordinal) ? $"'{retained.Database}' belongs to '{retainedOwner}'"
            : retainedOwner is not null && targetOwner is not null ? $"both '{database.Value}' and the retained '{retained.Database}' exist"
            : retainedOwner is null && !string.Equals(targetOwner, app.Value, StringComparison.Ordinal) ? $"neither the retained '{retained.Database}' nor '{database.Value}' of this app exists"
            : null;
        if (problem is not null)
        {
            throw new AtriumToolException(AtriumExitCode.Error, $"Cannot re-attach '{app.Value}': {problem}. Nothing was changed.");
        }

        if (retainedOwner is not null)
        {
            await admin.ExecuteAsync(AppSqlBuilder.RenameDatabase(retained.Database, database.Value), cancellationToken).ConfigureAwait(false);
            logger.LogInformation("Re-attached the retained database {Retained} as {Database}.", retained.Database, database.Value);
        }

        return retained;
    }

    private AppEntry Entry(RegisterAppOptions options, DatabaseName database, string target, AppEntry? existing, AtriumRegistry registry) => new(
        Id: options.App.Value,
        Instance: null,
        AppVersion: options.AppVersion ?? existing?.AppVersion ?? DefaultAppVersion,
        Database: database.Value,
        Role: options.App.Value,
        ServiceName: options.ServiceName,
        ServiceAccount: options.ServiceAccount,
        SttClient: options.App.Value,
        Models: options.Models ?? existing?.Models ?? [],
        RegisteredAt: existing?.RegisteredAt ?? time.GetUtcNow(),
        AtriumMinVersion: options.AtriumMinVersion ?? existing?.AtriumMinVersion ?? registry.AtriumVersion,
        KeyringDir: options.KeyringDir,
        KeyringCertFile: options.KeyringCertFile,
        KeyringCertPasswordFile: options.KeyringCertPasswordFile,
        CredentialsDir: target);

    [GeneratedRegex(@"^[0-9]+\.[0-9]+\.[0-9]+\z", RegexOptions.CultureInvariant)]
    private static partial Regex AppVersion();

    [GeneratedRegex(@"^[A-Za-z0-9_.-]{1,80}\z", RegexOptions.CultureInvariant)]
    private static partial Regex ServiceName();
}
