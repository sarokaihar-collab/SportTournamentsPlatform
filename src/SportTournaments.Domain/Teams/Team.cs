using SportTournaments.Domain.Exceptions;

namespace SportTournaments.Domain.Teams;

public sealed class Team
{
    private const int _maxNameLength = 100;

    // Конструктор для EF Core
    private Team()
    {
    }

    public Team(string name)
    {
        Id = Guid.NewGuid();
        Rename(name);
        CreatedAtUtc = DateTimeOffset.UtcNow;
    }

    public Guid Id { get; private set; }

    public string Name { get; private set; } = string.Empty;

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public void Rename(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new DomainValidationException("Team name cannot be empty.", nameof(name));
        }

        var normalizedName = name.Trim();

        if (normalizedName.Length > _maxNameLength)
        {
            throw new DomainValidationException($"Team name cannot exceed {_maxNameLength} characters.", nameof(name));
        }

        Name = normalizedName;
    }
}
