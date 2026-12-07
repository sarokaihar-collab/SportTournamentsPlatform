using SportTournaments.Domain.Exceptions;
using SportTournaments.Domain.Teams;

namespace SportTournaments.UnitTests.Domain.Teams;

public sealed class TeamTests
{
    [Fact]
    public void ConstructorWithValidNameCreatesTeamAndTrimsName()
    {
        // Arrange
        const string name = "  FC Barcelona  ";

        // Act
        var team = new Team(name);

        // Assert
        Assert.NotEqual(Guid.Empty, team.Id);
        Assert.Equal("FC Barcelona", team.Name);
        Assert.NotEqual(default, team.CreatedAtUtc);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void ConstructorWithEmptyNameThrowsArgumentException(string name)
    {
        // Act & Assert
        Assert.Throws<DomainValidationException>(() => new Team(name));
    }

    [Fact]
    public void ConstructorWithNameLongerThan100CharactersThrowsException()
    {
        // Arrange
        var name = new string('A', 101);

        // Act & Assert
        Assert.Throws<DomainValidationException>(() => new Team(name));
    }

    [Fact]
    public void RenameWithValidNameUpdatesNameAndTrimsWhitespace()
    {
        // Arrange
        var team = new Team("FC Barcelona");

        // Act
        team.Rename("  Real Madrid  ");

        // Assert
        Assert.Equal("Real Madrid", team.Name);
    }

    [Fact]
    public void RenameWithEmptyNameThrowsArgumentException()
    {
        // Arrange
        var team = new Team("FC Barcelona");

        // Act & Assert
        Assert.Throws<DomainValidationException>(() => team.Rename(" "));
    }
}
