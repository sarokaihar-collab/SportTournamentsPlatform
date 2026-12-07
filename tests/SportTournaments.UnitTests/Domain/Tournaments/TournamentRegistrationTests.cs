using SportTournaments.Domain;
using SportTournaments.Domain.Enums;
using SportTournaments.Domain.Exceptions;

namespace SportTournaments.UnitTests.Domain.Tournaments;

public sealed class TournamentRegistrationTests
{
    [Theory]
    [InlineData(RegistrationStatus.Confirmed)]
    [InlineData(RegistrationStatus.Waitlisted)]
    public void ConstructorWithValidDataCreatesRegistration(
        RegistrationStatus initialStatus)
    {
        var tournamentId = Guid.NewGuid();
        var teamId = Guid.NewGuid();

        var registration = new TournamentRegistration(tournamentId, teamId, initialStatus);

        Assert.NotEqual(Guid.Empty, registration.Id);
        Assert.Equal(tournamentId, registration.TournamentId);
        Assert.Equal(teamId, registration.TeamId);
        Assert.Equal(initialStatus, registration.Status);
        Assert.NotEqual(default, registration.RegisteredAtUtc);
    }

    [Fact]
    public void ConstructorWithEmptyTournamentIdThrowsException()
    {
        Assert.Throws<DomainValidationException>(() => new TournamentRegistration(Guid.Empty, Guid.NewGuid(), RegistrationStatus.Confirmed));
    }

    [Fact]
    public void ConstructorWithEmptyTeamIdThrowsException()
    {
        Assert.Throws<DomainValidationException>(() => new TournamentRegistration(Guid.NewGuid(), Guid.Empty, RegistrationStatus.Confirmed));
    }

    [Fact]
    public void ConstructorWithCancelledStatusThrowsException()
    {
        Assert.Throws<DomainValidationException>(() => new TournamentRegistration(Guid.NewGuid(), Guid.NewGuid(), RegistrationStatus.Cancelled));
    }

    [Fact]
    public void ConfirmFromWaitlistWhenWaitlistedChangesStatus()
    {
        var registration = CreateRegistration(RegistrationStatus.Waitlisted);

        registration.ConfirmFromWaitlist();

        Assert.Equal(RegistrationStatus.Confirmed, registration.Status);
    }

    [Fact]
    public void ConfirmFromWaitlistWhenAlreadyConfirmedThrowsException()
    {
        var registration = CreateRegistration(RegistrationStatus.Confirmed);

        Assert.Throws<DomainOperationNotAllowedException>(registration.ConfirmFromWaitlist);
        Assert.Equal(RegistrationStatus.Confirmed, registration.Status);
    }

    [Theory]
    [InlineData(RegistrationStatus.Confirmed)]
    [InlineData(RegistrationStatus.Waitlisted)]
    public void CancelWhenNotCancelledChangesStatus(RegistrationStatus initialStatus)
    {
        var registration = CreateRegistration(initialStatus);

        registration.Cancel();

        Assert.Equal(RegistrationStatus.Cancelled, registration.Status);
    }

    [Fact]
    public void CancelWhenAlreadyCancelledThrowsException()
    {
        var registration = CreateRegistration(RegistrationStatus.Confirmed);

        registration.Cancel();

        Assert.Throws<DomainOperationNotAllowedException>(registration.Cancel);
        Assert.Equal(RegistrationStatus.Cancelled, registration.Status);
    }

    [Fact]
    public void ReRegisterWhenCancelledUpdatesStatusAndRegistrationTime()
    {
        var registration = new TournamentRegistration(Guid.NewGuid(), Guid.NewGuid(), RegistrationStatus.Confirmed);

        registration.Cancel();

        var registrationId = registration.Id;
        var newRegistrationTime = new DateTimeOffset(2026, 10, 16, 10, 0, 0, TimeSpan.FromHours(3));

        registration.ReRegister(RegistrationStatus.Waitlisted, newRegistrationTime);

        Assert.Equal(RegistrationStatus.Waitlisted, registration.Status);
        Assert.Equal(newRegistrationTime.ToUniversalTime(), registration.RegisteredAtUtc);
        Assert.Equal(registrationId, registration.Id);
    }

    [Fact]
    public void ReRegisterWhenNotCancelledThrowsInvalidOperationException()
    {
        var registration = new TournamentRegistration(Guid.NewGuid(), Guid.NewGuid(), RegistrationStatus.Confirmed);

        Assert.Throws<DomainOperationNotAllowedException>(() => registration.ReRegister(RegistrationStatus.Waitlisted, DateTimeOffset.UtcNow));
    }

    [Fact]
    public void ReRegisterWhenStatusIsInvalidThrowsArgumentOutOfRangeException()
    {
        var registration = new TournamentRegistration(Guid.NewGuid(), Guid.NewGuid(), RegistrationStatus.Confirmed);

        registration.Cancel();

        Assert.Throws<DomainValidationException>(() => registration.ReRegister(RegistrationStatus.Cancelled, DateTimeOffset.UtcNow));
    }

    private static TournamentRegistration CreateRegistration(RegistrationStatus status)
    {
        return new TournamentRegistration(Guid.NewGuid(), Guid.NewGuid(), status);
    }
}
