using SportTournaments.Domain.Exceptions;

namespace SportTournaments.Domain.Common;

public sealed class UserIdentity
{
    private const int _maxIssuerLength = 500;
    private const int _maxSubjectLength = 255;

    // Constructor used by EF Core.
    private UserIdentity()
    {
    }

    public UserIdentity(Guid userId, string issuer, string subject)
    {
        if (userId == Guid.Empty)
        {
            throw new DomainValidationException("User ID cannot be empty.", nameof(userId));
        }

        Id = Guid.NewGuid();
        UserId = userId;
        Issuer = ValidateIssuer(issuer);
        Subject = ValidateSubject(subject);
    }

    public Guid Id { get; private set; }

    public Guid UserId { get; private set; }

    public string Issuer { get; private set; } = string.Empty;

    public string Subject { get; private set; } = string.Empty;

    private static string ValidateIssuer(string issuer)
    {
        if (string.IsNullOrWhiteSpace(issuer))
        {
            throw new DomainValidationException("Issuer cannot be empty.", nameof(issuer));
        }

        if (issuer.Length > _maxIssuerLength)
        {
            throw new DomainValidationException($"Issuer cannot exceed {_maxIssuerLength} characters.", nameof(issuer));
        }

        return issuer;
    }

    private static string ValidateSubject(string subject)
    {
        if (string.IsNullOrWhiteSpace(subject))
        {
            throw new DomainValidationException("Subject cannot be empty.", nameof(subject));
        }

        if (subject.Length > _maxSubjectLength)
        {
            throw new DomainValidationException($"Subject cannot exceed {_maxSubjectLength} characters.", nameof(subject));
        }

        return subject;
    }
}
