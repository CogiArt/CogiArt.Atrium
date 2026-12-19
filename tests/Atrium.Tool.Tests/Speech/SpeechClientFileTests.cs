// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Paths;
using Atrium.Tool.Speech;
using Atrium.Tool.Tests.Support;
using Shouldly;

namespace Atrium.Tool.Tests.Speech;

[TestFixture]
public class SpeechClientFileTests
{
    private string _root = null!;
    private WindowsAtriumLayout _layout = null!;
    private FakeAclWriter _acl = null!;

    [SetUp]
    public void SetUp()
    {
        _root = Directory.CreateTempSubdirectory().FullName;
        _layout = new WindowsAtriumLayout(Path.Combine(_root, "data"), Path.Combine(_root, "program"));
        Directory.CreateDirectory(_layout.Speech);
        _acl = new FakeAclWriter();
    }

    [TearDown]
    public void TearDown() => Directory.Delete(_root, true);

    [Test]
    public void Lines_are_sorted_below_the_header_and_keep_the_folder_acl()
    {
        var file = new SpeechClientFile(_layout, _acl);

        file.Set("regista", "bb");
        file.Set("distill", "aa");

        File.ReadAllText(file.Path).ShouldBe(SpeechServiceProvisioner.ClientsHeader + "distill aa\nregista bb\n");
        _acl.Calls.ShouldContain(call => call.Path == file.Path && call.Spec == SpeechServiceProvisioner.SpeechFolderAcl);
    }

    [Test]
    public void Set_replaces_and_remove_drops_one_app()
    {
        var file = new SpeechClientFile(_layout, _acl);
        file.Set("distill", "aa");
        file.Set("pennino", "cc");

        file.Set("distill", "dd");
        file.Remove("pennino");

        File.ReadAllText(file.Path).ShouldBe(SpeechServiceProvisioner.ClientsHeader + "distill dd\n");
        file.Contains("pennino").ShouldBeFalse();
    }

    [Test]
    public void Remove_without_a_file_does_nothing()
    {
        var file = new SpeechClientFile(_layout, _acl);

        file.Remove("distill");

        File.Exists(file.Path).ShouldBeFalse();
    }

    [TestCase("pennino_two")]
    [TestCase("a")]
    [TestCase("Distill")]
    public void Name_the_speech_service_would_refuse_is_never_written(string app)
    {
        SpeechClientFile.IsValidName(app).ShouldBeFalse();
        Should.Throw<ArgumentException>(() => new SpeechClientFile(_layout, _acl).Set(app, "aa"));
    }

    [Test]
    public void Hash_is_lowercase_sha256_hex_of_the_utf8_key()
    {
        SpeechClientFile.Hash("abc").ShouldBe("ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad");
    }
}
