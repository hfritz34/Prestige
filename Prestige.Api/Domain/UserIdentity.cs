namespace Prestige.Api.Domain;

/// <summary>An authentication identity links to an application-owned account.</summary>
public sealed class UserIdentity
{
    public string Issuer { get; private set; } = "";
    public string Subject { get; private set; } = "";
    // A null link is a permanent sign-in revocation, not an unregistered identity.
    public string? UserId { get; private set; }
    public User? User { get; private set; }

    private UserIdentity() { }

    public UserIdentity(string issuer, string subject, User user)
    {
        Issuer = issuer;
        Subject = subject;
        User = user;
        UserId = user.Id;
    }
}
