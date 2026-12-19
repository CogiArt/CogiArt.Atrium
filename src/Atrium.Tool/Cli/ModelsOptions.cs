// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Apps;

namespace Atrium.Tool.Cli;

/// <summary>
/// Arguments of <c>atrium models add|remove</c>.
/// </summary>
/// <param name="Add">True for add, false for remove.</param>
/// <param name="App">The app whose model need changes.</param>
/// <param name="Model">Model id.</param>
/// <param name="NoDownload">With add: record the need but download nothing.</param>
public sealed record ModelsOptions(bool Add, AppId App, string Model, bool NoDownload);
