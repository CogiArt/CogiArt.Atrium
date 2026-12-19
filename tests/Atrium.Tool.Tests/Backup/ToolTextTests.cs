// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Backup;
using Shouldly;

namespace Atrium.Tool.Tests.Backup;

[TestFixture]
public class ToolTextTests
{
    [Test]
    public void Control_characters_such_as_terminal_escapes_are_replaced_and_line_breaks_stay()
    {
        ToolText.Clean("ok\u001b[31mred\u0007\nnext\tcol").ShouldBe("ok?[31mred?\nnext\tcol");
    }
}
