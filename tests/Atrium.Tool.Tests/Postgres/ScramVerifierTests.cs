// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Security.Cryptography;
using System.Text;
using Atrium.Tool.Postgres;
using Shouldly;

namespace Atrium.Tool.Tests.Postgres;

[TestFixture]
public class ScramVerifierTests
{
    [Test]
    public void Verifier_matches_the_rfc_7677_example()
    {
        var salt = Convert.FromBase64String("W22ZaJ0SNY7soEsUEjb6gQ==");

        var verifier = ScramVerifier.Create("pencil", salt, 4096);

        verifier.ShouldStartWith("SCRAM-SHA-256$4096:W22ZaJ0SNY7soEsUEjb6gQ==$");
        var serverKey = Convert.FromBase64String(verifier.Split(':')[^1]);
        const string authMessage = "n=user,r=rOprNGfwEbeRWgbNEkqO,"
            + "r=rOprNGfwEbeRWgbNEkqO%hvYDpWUa2RaTCAfuxFIlj)hNlF$k0,s=W22ZaJ0SNY7soEsUEjb6gQ==,i=4096,"
            + "c=biws,r=rOprNGfwEbeRWgbNEkqO%hvYDpWUa2RaTCAfuxFIlj)hNlF$k0";
        Convert.ToBase64String(HMACSHA256.HashData(serverKey, Encoding.ASCII.GetBytes(authMessage)))
            .ShouldBe("6rriTRBi23WpRR/wtup+mMhUZUn/dB5nLTJRsjl95G4=");
    }

    [Test]
    public void Verifier_never_contains_the_password_and_uses_a_fresh_salt()
    {
        const string password = "Tr0ub4dor-and-more-characters-than-that";

        var first = ScramVerifier.Create(password);
        var second = ScramVerifier.Create(password);

        first.ShouldNotContain(password);
        first.ShouldNotBe(second);
        first.ShouldMatch(@"^SCRAM-SHA-256\$4096:[A-Za-z0-9+/=]{24}\$[A-Za-z0-9+/=]{44}:[A-Za-z0-9+/=]{44}$");
    }
}
