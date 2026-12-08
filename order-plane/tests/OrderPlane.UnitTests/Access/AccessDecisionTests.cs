using OrderPlane.Functions.Access;
using Xunit;

namespace OrderPlane.UnitTests.Access;

/// <summary>
/// Each refusal's <c>WWW-Authenticate</c> challenge, exactly as RFC 6750 §3 spells it.
/// <see href="https://www.rfc-editor.org/rfc/rfc6750#section-3"/>
/// </summary>
public sealed class AccessDecisionTests
{
    [Fact]
    public void No_token_gets_a_bare_challenge()
    {
        Assert.Equal("Bearer", AccessDecision.MissingToken.Challenge);
    }

    [Fact]
    public void A_refused_token_gets_its_error_code()
    {
        Assert.Equal("Bearer error=\"invalid_token\"", AccessDecision.InvalidToken.Challenge);
    }

    [Fact]
    public void A_missing_scope_names_the_scope_needed()
    {
        Assert.Equal("Bearer error=\"insufficient_scope\", scope=\"food.partner_api\"", AccessDecision.InsufficientScope.Challenge);
    }

    [Fact]
    public void An_allowed_call_gets_no_challenge()
    {
        Assert.Null(AccessDecision.Allowed.Challenge);
    }
}
