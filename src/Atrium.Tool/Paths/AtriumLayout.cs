// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Apps;

namespace Atrium.Tool.Paths;

/// <summary>
/// Folders and files of one Atrium installation; the platform layouts fill in the roots.
/// </summary>
public abstract class AtriumLayout
{
    public abstract string Root { get; }

    public abstract string Admin { get; }

    public abstract string Logs { get; }

    public abstract string SttModels { get; }

    public abstract string Speech { get; }

    public abstract string RegistryFile { get; }

    public abstract string LockFile { get; }

    public abstract string ModelsLockFile { get; }

    public abstract string BackupLockFile { get; }

    public abstract string BackupsRoot { get; }

    public abstract string PgDataRoot { get; }

    public abstract string ProgramBase { get; }

    public abstract string VersionsRoot { get; }

    public abstract string PgData(int major);

    public abstract string Backups(AppId app);

    public abstract string ProgramRoot(string atriumVersion);
}
