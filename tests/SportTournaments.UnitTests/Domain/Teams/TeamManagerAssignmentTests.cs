using SportTournaments.Domain.Exceptions;
using SportTournaments.Domain.Teams;

namespace SportTournaments.UnitTests.Domain.Teams;

public sealed class TeamManagerAssignmentTests
{
    [Fact]
    public void ConstructorWithValidIdsCreatesAssignment()
    {
        // Arrange
        var teamId = Guid.NewGuid();
        var managerId = Guid.NewGuid();

        // Act
        var assignment = new TeamManagerAssignment(teamId, managerId);

        // Assert
        Assert.NotEqual(Guid.Empty, assignment.Id);
        Assert.Equal(teamId, assignment.TeamId);
        Assert.Equal(managerId, assignment.ManagerId);
        Assert.NotEqual(default, assignment.AssignedAtUtc);
    }

    [Fact]
    public void ConstructorWithEmptyTeamIdThrowsArgumentException()
    {
        Assert.Throws<DomainValidationException>(() =>  new TeamManagerAssignment(Guid.Empty, Guid.NewGuid()));
    }

    [Fact]
    public void ConstructorWithEmptyManagerIdThrowsArgumentException()
    {
        Assert.Throws<DomainValidationException>(() =>  new TeamManagerAssignment(Guid.NewGuid(), Guid.Empty));
    }
}
