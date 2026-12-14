namespace OpsPortal.Api.Middleware;

/// <summary>The signed-in person for one request, set once by <see cref="SignedInUserMiddleware"/> (ADR-0027 §1).</summary>
public sealed class SignedInUser
{
    private PortalUser? _user;

    /// <summary>Throws on a route without sign-in, because no service should ask there.</summary>
    public PortalUser User
    {
        get
        {
            if (_user is null)
            {
                throw new InvalidOperationException("No one is signed in for this request.");
            }

            return _user;
        }
    }

    public void Set(PortalUser user)
    {
        _user = user;
    }
}
