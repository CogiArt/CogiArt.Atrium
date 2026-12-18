// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Payload;
using Shouldly;

namespace Atrium.Tool.Tests.Payload;

[TestFixture]
public class PeMachineTests
{
    [TestCase(int.MaxValue)]
    [TestCase(int.MaxValue - 16)]
    [TestCase(-5)]
    public void Pe_offset_beyond_the_file_is_not_a_pe(int peOffset)
    {
        var path = Path.GetTempFileName();
        try
        {
            var bytes = new byte[256];
            bytes[0] = (byte)'M';
            bytes[1] = (byte)'Z';
            BitConverter.GetBytes(peOffset).CopyTo(bytes, 0x3C);
            File.WriteAllBytes(path, bytes);

            PeMachine.Read(path).ShouldBeNull();
        }
        finally
        {
            File.Delete(path);
        }
    }
}
