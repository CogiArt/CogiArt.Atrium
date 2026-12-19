// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Cli;
using Atrium.Tool.Constants;

namespace Atrium.Tool.Speech;

/// <summary>
/// The models the pinned speech service (1.3.0) can install and the folders each one occupies below the models folder: the model's own
/// folder and the folder its download is unpacked in. Deleting a model only ever uses these names, never a name from outside.
/// </summary>
public static class SpeechModelCatalog
{
    private static readonly IReadOnlyDictionary<string, IReadOnlyList<string>> FoldersById = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal)
    {
        [AtriumNames.ParakeetModel] = ["sherpa-onnx-nemo-parakeet-tdt-0.6b-v3-int8", ".download"],
        [AtriumNames.RibbonModel] = ["sherpa-onnx-ribbon-1-int8", ".download-ribbon"],
        [AtriumNames.SupertonicModel] = ["sherpa-onnx-supertonic-3-tts-int8-2026-05-11", ".download-tts"],
    };

    public static IEnumerable<string> Ids => FoldersById.Keys;

    public static bool IsKnown(string model) => FoldersById.ContainsKey(model);

    public static void RequireKnown(string model)
    {
        if (!IsKnown(model))
        {
            throw new AtriumToolException(AtriumExitCode.Usage, $"'{model}' is not a model of the speech service.");
        }
    }

    public static IReadOnlyList<string> Folders(string model) => FoldersById[model];
}
