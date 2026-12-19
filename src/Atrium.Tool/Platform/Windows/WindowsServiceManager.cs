// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Atrium.Tool.Cli;
using Atrium.Tool.Constants;

namespace Atrium.Tool.Platform.Windows;

/// <summary>
/// Windows services through the service control manager. Reading works for any service; creating, changing, starting, stopping
/// and deleting is allowed only for Atrium's own services (AtriumPostgres, AtriumSpeech), so no code path can alter a foreign one.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class WindowsServiceManager : IServiceManager
{
    private const string ServicesKey = @"SYSTEM\CurrentControlSet\Services\";
    private const string EnvironmentValue = "Environment";
    private static readonly string[] OwnServices = [AtriumNames.PostgresService, AtriumNames.SpeechService];
    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(250);

    public bool Exists(string name)
    {
        using var service = Open(name, ScmNative.ServiceQueryStatus, ScmNative.ScManagerConnect, mustExist: false);
        return service is not null;
    }

    public void CreateOrUpdate(ServiceSpec spec)
    {
        EnsureOwn(spec.Name);
        using var manager = Handle.Manager(ScmNative.ScManagerAllAccess);
        using var existing = Open(spec.Name, ScmNative.ServiceAllAccess, ScmNative.ScManagerAllAccess, mustExist: false);
        Handle service;
        if (existing is null)
        {
            service = Handle.Checked(
                ScmNative.CreateService(
                    manager.Value, spec.Name, spec.DisplayName ?? spec.Name, ScmNative.ServiceAllAccess, ScmNative.ServiceWin32OwnProcess,
                    ScmNative.ServiceAutoStart, ScmNative.ServiceErrorNormal, spec.BinaryPathWithArgs, null, IntPtr.Zero, null, spec.Account, null),
                $"create service {spec.Name}");
        }
        else
        {
            Check(
                ScmNative.ChangeServiceConfig(
                    existing.Value, ScmNative.ServiceWin32OwnProcess, ScmNative.ServiceAutoStart, ScmNative.ServiceErrorNormal,
                    spec.BinaryPathWithArgs, null, IntPtr.Zero, null, spec.Account, null, spec.DisplayName),
                $"change service {spec.Name}");
            service = existing;
        }

        using (service)
        {
            WriteEnvironment(spec);
            if (spec.Description is not null)
            {
                var description = new ScmNative.ServiceDescription { Description = spec.Description };
                Check(ScmNative.ChangeServiceConfig2(service.Value, ScmNative.ServiceConfigDescription, ref description), $"describe service {spec.Name}");
            }
        }
    }

    public void Start(string name, TimeSpan timeout)
    {
        EnsureOwn(name);
        using var service = Open(name, ScmNative.ServiceAllAccess, ScmNative.ScManagerConnect, mustExist: true)!;
        if (!ScmNative.StartService(service.Value, 0, null) && Marshal.GetLastWin32Error() != ScmNative.ErrorServiceAlreadyRunning)
        {
            throw Failure($"start service {name}");
        }

        WaitFor(service, name, ScmNative.StateRunning, timeout);
    }

    public void Stop(string name, TimeSpan timeout)
    {
        EnsureOwn(name);
        using var service = Open(name, ScmNative.ServiceAllAccess, ScmNative.ScManagerConnect, mustExist: false);
        if (service is null)
        {
            return;
        }

        var before = Status(service, name);
        var started = Stopwatch.StartNew();
        if (!ScmNative.ControlService(service.Value, ScmNative.ServiceControlStop, out _) && Marshal.GetLastWin32Error() != ScmNative.ErrorServiceNotActive)
        {
            throw Failure($"stop service {name}");
        }

        WaitFor(service, name, ScmNative.StateStopped, timeout);
        WaitForExit(before.ProcessId, name, timeout - started.Elapsed);
    }

    private static void WaitForExit(uint processId, string name, TimeSpan remaining)
    {
        if (processId == 0)
        {
            return;
        }

        try
        {
            using var process = Process.GetProcessById((int)processId);
            if (!process.WaitForExit(remaining > TimeSpan.Zero ? remaining : TimeSpan.Zero))
            {
                throw new InvalidOperationException($"Service {name} reports stopped, but its process {processId} did not exit.");
            }
        }
        catch (ArgumentException)
        {
        }
    }

    public void Delete(string name)
    {
        EnsureOwn(name);
        using var service = Open(name, ScmNative.ServiceAllAccess, ScmNative.ScManagerConnect, mustExist: false);
        if (service is not null && !ScmNative.DeleteService(service.Value) && Marshal.GetLastWin32Error() != ScmNative.ErrorServiceMarkedForDelete)
        {
            throw Failure($"delete service {name}");
        }
    }

    public int? ProcessId(string name)
    {
        using var service = Open(name, ScmNative.ServiceQueryStatus, ScmNative.ScManagerConnect, mustExist: false);
        if (service is null)
        {
            return null;
        }

        var status = Status(service, name);
        return status.CurrentState == ScmNative.StateRunning && status.ProcessId != 0 ? (int)status.ProcessId : null;
    }

    public string? BinaryPath(string name)
    {
        using var service = Open(name, ScmNative.ServiceQueryConfig, ScmNative.ScManagerConnect, mustExist: false);
        if (service is null)
        {
            return null;
        }

        ScmNative.QueryServiceConfigNative(service.Value, IntPtr.Zero, 0, out var needed);
        if (Marshal.GetLastWin32Error() != ScmNative.ErrorInsufficientBuffer)
        {
            throw Failure($"read the configuration of service {name}");
        }

        var buffer = Marshal.AllocHGlobal(needed);
        try
        {
            Check(ScmNative.QueryServiceConfigNative(service.Value, buffer, needed, out _), $"read the configuration of service {name}");
            var config = Marshal.PtrToStructure<ScmNative.QueryServiceConfig>(buffer);
            return Marshal.PtrToStringUni(config.BinaryPathName);
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    private static void WriteEnvironment(ServiceSpec spec)
    {
        using var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(ServicesKey + spec.Name, writable: true)
            ?? throw new InvalidOperationException($"The registry key of service {spec.Name} is missing.");
        if (spec.Environment is null)
        {
            key.DeleteValue(EnvironmentValue, throwOnMissingValue: false);
        }
        else
        {
            key.SetValue(EnvironmentValue, spec.Environment.ToArray(), Microsoft.Win32.RegistryValueKind.MultiString);
        }
    }

    private static void EnsureOwn(string name)
    {
        if (!OwnServices.Contains(name, StringComparer.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException($"Atrium never changes the service {name}.");
        }
    }

    private static Handle? Open(string name, uint access, uint managerAccess, bool mustExist)
    {
        using var manager = Handle.Manager(managerAccess);
        var service = ScmNative.OpenService(manager.Value, name, access);
        if (service != IntPtr.Zero)
        {
            return new Handle(service);
        }

        if (!mustExist && Marshal.GetLastWin32Error() == ScmNative.ErrorServiceDoesNotExist)
        {
            return null;
        }

        throw Failure($"open service {name}");
    }

    private static ScmNative.ServiceStatusProcess Status(Handle service, string name)
    {
        Check(
            ScmNative.QueryServiceStatusEx(service.Value, ScmNative.ScStatusProcessInfo, out var status, Marshal.SizeOf<ScmNative.ServiceStatusProcess>(), out _),
            $"query service {name}");
        return status;
    }

    private static void WaitFor(Handle service, string name, uint state, TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (true)
        {
            var status = Status(service, name);
            if (status.CurrentState == state)
            {
                return;
            }

            if (state == ScmNative.StateRunning && status.CurrentState == ScmNative.StateStopped)
            {
                throw new AtriumToolException(
                    AtriumExitCode.Unhealthy, $"Service {name} stopped while starting (exit code {status.Win32ExitCode}/{status.ServiceSpecificExitCode}).");
            }

            if (DateTime.UtcNow > deadline)
            {
                throw new AtriumToolException(AtriumExitCode.Unhealthy, $"Service {name} did not reach state {state} within {timeout}.");
            }

            Thread.Sleep(PollInterval);
        }
    }

    private static void Check(bool ok, string action)
    {
        if (!ok)
        {
            throw Failure(action);
        }
    }

    private static AtriumToolException Failure(string action) =>
        new(AtriumExitCode.Error, $"Could not {action}: {new Win32Exception(Marshal.GetLastWin32Error()).Message}");

    private sealed class Handle(IntPtr value) : IDisposable
    {
        public IntPtr Value { get; } = value;

        public static Handle Manager(uint access) => Checked(ScmNative.OpenSCManager(null, null, access), "open the service control manager");

        public static Handle Checked(IntPtr value, string action) => value == IntPtr.Zero ? throw Failure(action) : new Handle(value);

        public void Dispose() => ScmNative.CloseServiceHandle(Value);
    }
}
