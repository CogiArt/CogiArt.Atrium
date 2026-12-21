// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Shouldly;

namespace Atrium.Tool.Tests.Schema;

[TestFixture]
public class SchemaSampleTests
{
    [TestCase(SchemaFiles.Registry, SchemaFiles.RegistryFull)]
    [TestCase(SchemaFiles.Registry, SchemaFiles.RegistryEmpty)]
    [TestCase(SchemaFiles.BackupIndex, SchemaFiles.BackupIndexSample)]
    [TestCase(SchemaFiles.BackupHeader, SchemaFiles.BackupHeaderSample)]
    public void Every_sample_validates_against_its_schema(string schema, string sample)
    {
        var result = SchemaFiles.Evaluate(schema, SchemaFiles.Sample(sample));

        result.IsValid.ShouldBeTrue(Describe(result));
    }

    [Test]
    public void Registry_with_unknown_top_level_key_is_rejected()
    {
        var registry = SchemaFiles.Sample(SchemaFiles.RegistryFull).AsObject();
        registry["unexpected"] = true;

        SchemaFiles.Evaluate(SchemaFiles.Registry, registry).IsValid.ShouldBeFalse();
    }

    [Test]
    public void Registry_with_sign_in_key_is_rejected()
    {
        var registry = SchemaFiles.Sample(SchemaFiles.RegistryEmpty).AsObject();
        registry["signIn"] = new JsonObject();

        SchemaFiles.Evaluate(SchemaFiles.Registry, registry).IsValid.ShouldBeFalse();
    }

    [Test]
    public void Registry_with_higher_schema_version_is_rejected()
    {
        var registry = SchemaFiles.Sample(SchemaFiles.RegistryEmpty).AsObject();
        registry["schemaVersion"] = 2;

        SchemaFiles.Evaluate(SchemaFiles.Registry, registry).IsValid.ShouldBeFalse();
    }

    [Test]
    public void Confirmed_recovery_key_without_public_key_is_rejected()
    {
        var registry = SchemaFiles.Sample(SchemaFiles.RegistryFull);
        registry["backup"]!["recoveryKey"]!.AsObject().Remove("publicKey");

        SchemaFiles.Evaluate(SchemaFiles.Registry, registry).IsValid.ShouldBeFalse();
    }

    [Test]
    public void App_id_with_upper_case_is_rejected()
    {
        var registry = SchemaFiles.Sample(SchemaFiles.RegistryFull);
        registry["apps"]![0]!["id"] = "Dictor";

        SchemaFiles.Evaluate(SchemaFiles.Registry, registry).IsValid.ShouldBeFalse();
    }

    [Test]
    public void Certificate_key_wrapped_by_the_app_key_is_rejected()
    {
        var header = SchemaFiles.Sample(SchemaFiles.BackupHeaderSample);
        header["certificateKey"]!["wraps"]!.AsArray()
            .Add(new JsonObject { ["kind"] = "app", ["keyId"] = "auditus", ["wrappedKey"] = "c2FtcGxl" });

        SchemaFiles.Evaluate(SchemaFiles.BackupHeader, header).IsValid.ShouldBeFalse();
    }

    [TestCase("https://127.0.0.1:5601/")]
    [TestCase("http://0.0.0.0:5601/")]
    [TestCase("http://127.0.0.2:5601/")]
    [TestCase("http://localhost.evil.com:5601/")]
    [TestCase("http://127.0.0.1.evil.com:5601/")]
    [TestCase("http://user@127.0.0.1:5601/")]
    [TestCase("http://127.0.0.1/")]
    [TestCase("http://127.0.0.1:80/")]
    [TestCase("http://127.0.0.1:1023/")]
    [TestCase("http://127.0.0.1:70000/")]
    [TestCase("http://127.0.0.1:65536/")]
    [TestCase("http://127.0.0.1:05601/")]
    [TestCase("http://127.0.0.1:5601/app")]
    [TestCase("http://127.0.0.1:5601/?x=1")]
    [TestCase("http://127.0.0.1:5601/#top")]
    [TestCase("http://127.0.0.1:5601")]
    [TestCase("http://127.0.0.1:5601/\n")]
    [TestCase("http://example.com:5601/")]
    public void Shell_origin_that_is_not_a_loopback_origin_is_rejected(string origin)
    {
        var registry = SchemaFiles.Sample(SchemaFiles.RegistryFull);
        registry["apps"]![0]!["shell"]!["origin"] = origin;

        SchemaFiles.Evaluate(SchemaFiles.Registry, registry).IsValid.ShouldBeFalse(origin);
    }

    [TestCase("http://127.0.0.1:5601/")]
    [TestCase("http://localhost:5601/")]
    [TestCase("http://127.0.0.1:1024/")]
    [TestCase("http://localhost:65535/")]
    public void Shell_origin_that_is_a_loopback_origin_is_accepted(string origin)
    {
        var registry = SchemaFiles.Sample(SchemaFiles.RegistryFull);
        registry["apps"]![0]!["shell"]!["origin"] = origin;

        var result = SchemaFiles.Evaluate(SchemaFiles.Registry, registry);

        result.IsValid.ShouldBeTrue(origin + Environment.NewLine + Describe(result));
    }

    [Test]
    public void Shell_without_origin_is_rejected()
    {
        var registry = SchemaFiles.Sample(SchemaFiles.RegistryFull);
        registry["apps"]![0]!["shell"]!.AsObject().Remove("origin");

        SchemaFiles.Evaluate(SchemaFiles.Registry, registry).IsValid.ShouldBeFalse();
    }

    [Test]
    public void Shell_with_unknown_member_is_rejected()
    {
        var registry = SchemaFiles.Sample(SchemaFiles.RegistryFull);
        registry["apps"]![0]!["shell"]!["unexpected"] = true;

        SchemaFiles.Evaluate(SchemaFiles.Registry, registry).IsValid.ShouldBeFalse();
    }

    [TestCase("")]
    [TestCase("Dictor\nline")]
    [TestCase("Dictor\n")]
    public void Shell_name_that_is_empty_or_has_control_characters_is_rejected(string name)
    {
        var registry = SchemaFiles.Sample(SchemaFiles.RegistryFull);
        registry["apps"]![0]!["shell"]!["name"] = name;

        SchemaFiles.Evaluate(SchemaFiles.Registry, registry).IsValid.ShouldBeFalse();
    }

    [TestCase("Not An Id")]
    [TestCase("")]
    [TestCase("Dictor")]
    public void Shell_role_key_that_is_not_an_identifier_is_rejected(string roleKey)
    {
        var registry = SchemaFiles.Sample(SchemaFiles.RegistryFull);
        registry["apps"]![0]!["shell"]!["roleKey"] = roleKey;

        SchemaFiles.Evaluate(SchemaFiles.Registry, registry).IsValid.ShouldBeFalse();
    }

    [Test]
    public void App_without_shell_stays_valid()
    {
        var registry = SchemaFiles.Sample(SchemaFiles.RegistryFull);
        registry["apps"]![0]!.AsObject().Remove("shell");

        var result = SchemaFiles.Evaluate(SchemaFiles.Registry, registry);

        result.IsValid.ShouldBeTrue(Describe(result));
    }

    [Test]
    public void Shell_with_only_an_origin_is_valid()
    {
        var registry = SchemaFiles.Sample(SchemaFiles.RegistryFull);
        registry["apps"]![1]!["shell"] = new JsonObject { ["origin"] = "http://localhost:5602/" };

        var result = SchemaFiles.Evaluate(SchemaFiles.Registry, registry);

        result.IsValid.ShouldBeTrue(Describe(result));
    }
    [Test]
    public void Registry_sample_from_spec_section_8_5_validates()
    {
        var block = Regex.Match(SchemaFiles.SpecText(), @"### 8\.5[\s\S]*?```json\s*(?<json>[\s\S]*?)```").Groups["json"].Value;
        block.ShouldNotBeNullOrWhiteSpace();
        var registry = JsonNode.Parse(block)!;
        registry["installId"] = "6f1c2a0e-3b7d-4c55-9a1e-2d8f4b6c7e90";
        registry["apps"]![0]!["registeredAt"] = "2026-12-18T10:15:00+01:00";
        registry["retained"]![0]!["since"] = "2026-12-18T12:00:00+01:00";
        registry["backup"]!["recoveryKey"]!["id"] = "QX4M-7KPA-2B9C";
        registry["backup"]!["recoveryKey"]!["publicKey"] = "MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAE";

        var result = SchemaFiles.Evaluate(SchemaFiles.Registry, registry);

        result.IsValid.ShouldBeTrue(Describe(result));
    }

    private static string Describe(Json.Schema.EvaluationResults result) =>
        string.Join(Environment.NewLine, (result.Details ?? [])
            .Where(detail => detail.Errors is { Count: > 0 })
            .Select(detail => $"{detail.InstanceLocation}: {string.Join("; ", detail.Errors!.Values)}"));
}
