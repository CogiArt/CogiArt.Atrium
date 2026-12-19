// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Security;
using Atrium.Tool.Constants;

namespace Atrium.Tool.Platform.Windows;

/// <summary>
/// The definition of the nightly backup task: runs as SYSTEM with the highest privileges at 02:30 plus a random delay of up to 30
/// minutes, starts as soon as possible after a missed start, never runs twice at once and may run for 8 hours.
/// </summary>
public static class NightlyTaskXml
{
    public const string StartTime = "02:30:00";
    public const string RandomDelay = "PT30M";
    public const string TimeLimit = "PT8H";
    private const string SystemSid = "S-1-5-18";
    private const string FirstDay = "2026-01-01";

    public static string Build(string toolPath) => $"""
        <?xml version="1.0" encoding="UTF-16"?>
        <Task version="1.4" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
          <RegistrationInfo><Description>Atrium nightly backup of every app database.</Description></RegistrationInfo>
          <Triggers>
            <CalendarTrigger>
              <StartBoundary>{FirstDay}T{StartTime}</StartBoundary>
              <Enabled>true</Enabled>
              <RandomDelay>{RandomDelay}</RandomDelay>
              <ScheduleByDay><DaysInterval>1</DaysInterval></ScheduleByDay>
            </CalendarTrigger>
          </Triggers>
          <Principals>
            <Principal id="Author"><UserId>{SystemSid}</UserId><RunLevel>HighestAvailable</RunLevel></Principal>
          </Principals>
          <Settings>
            <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
            <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
            <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
            <StartWhenAvailable>true</StartWhenAvailable>
            <ExecutionTimeLimit>{TimeLimit}</ExecutionTimeLimit>
            <Enabled>true</Enabled>
          </Settings>
          <Actions Context="Author">
            <Exec><Command>{SecurityElement.Escape(toolPath)}</Command><Arguments>backup --all --reason nightly</Arguments></Exec>
          </Actions>
        </Task>
        """;
}
