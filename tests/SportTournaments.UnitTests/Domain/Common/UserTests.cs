using SportTournaments.Domain.Common;
using SportTournaments.Domain.Exceptions;

namespace SportTournaments.UnitTests.Domain.Common;

public sealed class UserTests
{
    [Fact]
    public void ConstructorWithValidDisplayNameCreatesUserAndTrimsName()
    {
        var user = new User("  Alex Smith  ", "Test@gmail.com");

        Assert.NotEqual(Guid.Empty, user.Id);
        Assert.Equal("Alex Smith", user.DisplayName);
        Assert.NotEqual(default, user.CreatedAtUtc);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void ConstructorWithEmptyDisplayNameThrowsArgumentException(string displayName)
    {
        Assert.Throws<DomainValidationException>(() => new User(displayName, "Test@gmail.com"));
    }

    [Fact]
    public void ConstructorWithDisplayNameLongerThan100CharactersThrowsException()
    {
        var displayName = new string('A', 101);

        Assert.Throws<DomainValidationException>(() => new User(displayName, "Test@gmail.com"));
    }

    [Fact]
    public void RenameWithValidDisplayNameUpdatesAndTrimsName()
    {
        var user = new User("Alex Smith", "Test@gmail.com");

        user.Rename("  John Smith  ");

        Assert.Equal("John Smith", user.DisplayName);
    }

    [Fact]
    public void RenameWithEmptyDisplayNameThrowsArgumentException()
    {
        var user = new User("Alex Smith", "Test@gmail.com");

        Assert.Throws<DomainValidationException>(() => user.Rename(" "));
    }
}
