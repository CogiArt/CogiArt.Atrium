// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Globalization;
using System.Text.Json;

namespace Atrium.Tool.Localization;

/// <summary>
/// Localised display names and descriptions of the two Atrium services from the embedded display-names.json. A language is given
/// as a tag (de, de-CH, it_IT) or a Windows LCID (1031, 2055, as Inno Setup passes it); unknown or missing languages fall back to en.
/// </summary>
/// <param name="languages">Names per two-letter language code.</param>
public sealed class DisplayNameTable(IReadOnlyDictionary<string, DisplayNames> languages)
{
    public const string Fallback = "en";

    private const string ResourceName = "Atrium.Tool.display-names.json";
    private const int PrimaryLanguageMask = 0x3FF;
    private static readonly char[] TagSeparators = ['-', '_'];
    private static readonly IReadOnlyDictionary<int, string> PrimaryLanguages = new Dictionary<int, string>
    {
        [0x07] = "de",
        [0x09] = "en",
        [0x0C] = "fr",
        [0x10] = "it",
    };

    private static readonly JsonSerializerOptions Options = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    public static DisplayNameTable Load()
    {
        using var stream = typeof(DisplayNameTable).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException($"The resource {ResourceName} is missing.");
        using var document = JsonDocument.Parse(stream);
        var languages = document.RootElement.EnumerateObject().ToDictionary(
            language => language.Name,
            language => new DisplayNames(
                Text(language.Value, nameof(DisplayNames.Postgres)),
                Text(language.Value, nameof(DisplayNames.PostgresDescription)),
                Text(language.Value, nameof(DisplayNames.Speech)),
                Text(language.Value, nameof(DisplayNames.SpeechDescription))),
            StringComparer.Ordinal);
        return new DisplayNameTable(languages);
    }

    public DisplayNames For(string? languageTagOrLcid) =>
        languages.TryGetValue(LanguageOf(languageTagOrLcid), out var names) ? names : languages[Fallback];

    private static string LanguageOf(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return Fallback;
        }

        if (int.TryParse(raw, NumberStyles.None, CultureInfo.InvariantCulture, out var lcid))
        {
            return PrimaryLanguages.TryGetValue(lcid & PrimaryLanguageMask, out var language) ? language : Fallback;
        }

        return raw.Split(TagSeparators)[0].ToLowerInvariant();
    }

    private static string Text(JsonElement language, string property) =>
        language.GetProperty(JsonNamingPolicy.CamelCase.ConvertName(property)).GetString()
            ?? throw new JsonException($"display-names.json lacks {property}.");
}
