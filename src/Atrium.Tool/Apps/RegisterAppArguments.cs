// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Text.RegularExpressions;
using Atrium.Tool.Paths;
using Atrium.Tool.Speech;

namespace Atrium.Tool.Apps;

/// <summary>
/// The checks of the <c>register-app</c> arguments that every platform shares: model names, plain short texts, version, service name
/// and absolute local paths. Returns the first problem, or null.
/// </summary>
public static partial class RegisterAppArguments
{
    private const int MaxTextLength = 256;

    public static string? Problem(RegisterAppOptions options)
    {
        var badModel = options.Models?.FirstOrDefault(model => !SpeechModelCatalog.IsKnown(model));
        var badText = new[] { options.ServiceAccount, options.ServiceName }.FirstOrDefault(text => text.Length > MaxTextLength || text.Any(char.IsControl));
        var badPath = new[] { options.KeyringDir, options.KeyringCertFile, options.KeyringCertPasswordFile, options.SecretsOut }
            .OfType<string>()
            .FirstOrDefault(path => !PathGuard.IsLocalAbsolute(path));
        return badModel is not null ? $"'{badModel}' is not a model of the speech service."
            : badText is not null ? "The service account and service name must be plain text of at most 256 characters."
            : options.AppVersion is { } version && !AppVersion().IsMatch(version) ? $"'{version}' is not a version (major.minor.patch)."
            : !ServiceName().IsMatch(options.ServiceName) ? $"'{options.ServiceName}' is not a service name."
            : badPath is not null ? $"'{badPath}' is not an absolute local path."
            : null;
    }

    [GeneratedRegex(@"^[0-9]+\.[0-9]+\.[0-9]+\z", RegexOptions.CultureInvariant)]
    private static partial Regex AppVersion();

    [GeneratedRegex(@"^[A-Za-z0-9_.-]{1,80}\z", RegexOptions.CultureInvariant)]
    private static partial Regex ServiceName();
}
