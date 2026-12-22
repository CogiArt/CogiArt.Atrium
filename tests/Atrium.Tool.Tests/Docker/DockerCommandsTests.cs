// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Linq.Expressions;
using System.Reflection;
using Atrium.Tool.Cli;
using Atrium.Tool.Constants;
using Atrium.Tool.Platform.Docker;
using Shouldly;

namespace Atrium.Tool.Tests.Docker;

[TestFixture]
public class DockerCommandsTests
{
    private static readonly string[] Allowed = [nameof(AtriumCommands.Ensure), nameof(AtriumCommands.RegisterApp), nameof(AtriumCommands.UnregisterApp)];

    private List<string> _ran = null!;

    [SetUp]
    public void SetUp() => _ran = [];

    [TestCase("status")]
    [TestCase("remove")]
    [TestCase("backup --all")]
    [TestCase("restore --app appa --backup file.atrbak")]
    [TestCase("models add --app appa --model parakeet-tdt-0.6b-v3-int8")]
    [TestCase("rotate-recovery-key")]
    [TestCase("backup-target --clear")]
    public void Commands_without_a_docker_implementation_are_usage_errors(string line)
    {
        var failure = Should.Throw<AtriumToolException>(() => Invoke(line));

        failure.Code.ShouldBe(AtriumExitCode.Usage);
        failure.Message.ShouldContain("not supported in the Docker flavour yet");
        _ran.ShouldBeEmpty();
    }

    [TestCase("ensure", "ensure")]
    [TestCase("register-app --app appa --service-account 10001 --service-name appa --secrets-out /s", "register-app")]
    [TestCase("unregister-app --app appa", "unregister-app")]
    public void Implemented_commands_still_run(string line, string expected)
    {
        Invoke(line).ShouldBe(0);

        _ran.ShouldBe([expected]);
    }

    [Test]
    public void Unregister_app_with_delete_data_is_a_usage_error_that_names_the_missing_backup_job()
    {
        var failure = Should.Throw<AtriumToolException>(() => Invoke("unregister-app --app appa --delete-data"));

        failure.Code.ShouldBe(AtriumExitCode.Usage);
        failure.Message.ShouldContain("backup job");
        _ran.ShouldBeEmpty();
    }

    [Test]
    public void Every_command_is_either_listed_as_allowed_or_refused()
    {
        var constructor = typeof(AtriumCommands).GetConstructors().Single();
        var commands = (AtriumCommands)constructor.Invoke(constructor.GetParameters().Select(parameter => Recording(parameter.ParameterType, parameter.Name!)).ToArray());

        var restricted = DockerCommands.Restrict(commands);

        foreach (var property in typeof(AtriumCommands).GetProperties())
        {
            _ran.Clear();
            var command = property.GetValue(restricted).ShouldBeAssignableTo<Delegate>(property.Name)!;
            var arguments = property.PropertyType.GetMethod(nameof(Action.Invoke))!.GetParameters()
                .Select(parameter => parameter.ParameterType.IsValueType ? Activator.CreateInstance(parameter.ParameterType) : null)
                .ToArray();
            if (Allowed.Contains(property.Name))
            {
                command.DynamicInvoke(arguments);
                _ran.ShouldBe([property.Name]);
                continue;
            }

            var failure = Should.Throw<TargetInvocationException>(() => command.DynamicInvoke(arguments), property.Name)
                .InnerException.ShouldBeOfType<AtriumToolException>();
            failure.Code.ShouldBe(AtriumExitCode.Usage);
            _ran.ShouldBeEmpty(property.Name);
        }
    }

    [Test]
    public void A_command_that_is_left_out_stays_left_out()
    {
        DockerCommands.Restrict(new AtriumCommands(_ => 0, _ => 0)).DevProvision.ShouldBeNull();
    }

    private Delegate Recording(Type type, string name)
    {
        var signature = type.GetMethod(nameof(Action.Invoke))!;
        var record = Expression.Call(Expression.Constant(this), nameof(Record), Type.EmptyTypes, Expression.Constant(name));
        return Expression.Lambda(Nullable.GetUnderlyingType(type) ?? type, record, signature.GetParameters().Select(parameter => Expression.Parameter(parameter.ParameterType))).Compile();
    }

    private int Invoke(string line)
    {
        var commands = new AtriumCommands(
            _ => Record("ensure"),
            _ => Record("status"),
            RegisterApp: _ => Record("register-app"),
            UnregisterApp: (_, _) => Record("unregister-app"),
            Remove: _ => Record("remove"),
            Models: _ => Record("models"),
            Backup: _ => Record("backup"),
            Restore: _ => Record("restore"),
            RotateRecoveryKey: () => Record("rotate-recovery-key"),
            BackupTarget: _ => Record("backup-target"));
        return AtriumCommandLine.Invoke(line.Split(' '), DockerCommands.Restrict(commands), TextWriter.Null);
    }

    public int Record(string command)
    {
        _ran.Add(command);
        return 0;
    }
}
