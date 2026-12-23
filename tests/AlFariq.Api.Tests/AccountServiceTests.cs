using System.Security.Claims;
using AlFariq.Domain;
using AlFariq.Infrastructure;

namespace AlFariq.Api.Tests;

/// <summary>US-032 : exporter ses données et supprimer son compte, dans le bon ordre et sous conditions.</summary>
public sealed class AccountServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 23, 10, 0, 0, TimeSpan.Zero);

    private readonly FakeStore _store = new();
    private readonly FakeAdmin _admin = new();
    private readonly Guid _user = Guid.NewGuid();

    private AccountService Service(bool configured = true) => new(
        _store, _admin, new AccountOptions(configured ? "https://x.supabase.test" : null, configured ? "secret" : null), new Clock());

    private static async Task<string> CodeOfAsync(Func<Task> action) =>
        (await action.Should().ThrowAsync<InvitationRequestException>()).Which.Code;

    private static ClaimsPrincipal Token(params string[] amr) =>
        new(new ClaimsIdentity(amr.Select(value => new Claim("amr", value)), "test"));

    [Fact]
    public async Task Nothing_is_deleted_without_an_explicit_confirmation()
    {
        // Act
        var code = await CodeOfAsync(() => Service().DeleteAsync(_user, new DeleteAccountRequest(false), true, CancellationToken.None));

        // Assert
        code.Should().Be("invalid");
        _store.Deleted.Should().BeEmpty();
        _admin.Deleted.Should().BeEmpty();
    }

    [Fact]
    public async Task Nothing_is_deleted_without_a_recent_sign_in()
    {
        // Act
        var code = await CodeOfAsync(() => Service().DeleteAsync(_user, new DeleteAccountRequest(true), false, CancellationToken.None));

        // Assert
        code.Should().Be("reauth_required");
        _store.Deleted.Should().BeEmpty();
    }

    [Fact]
    public async Task Nothing_is_deleted_when_the_account_service_is_not_configured()
    {
        // Act
        var code = await CodeOfAsync(() => Service(configured: false).DeleteAsync(_user, new DeleteAccountRequest(true), true, CancellationToken.None));

        // Assert
        code.Should().Be("unavailable");
        _store.Deleted.Should().BeEmpty();
    }

    [Fact]
    public async Task The_data_goes_first_then_the_sign_in_account_and_the_summary_is_given_back()
    {
        // Arrange
        _store.Result = new AccountDeleted(1, 2, 3);

        // Act
        var result = await Service().DeleteAsync(_user, new DeleteAccountRequest(true), true, CancellationToken.None);

        // Assert
        result.Should().Be(new AccountDeleted(1, 2, 3));
        _store.Deleted.Should().Equal(_user);
        _admin.Deleted.Should().Equal(_user);
        _store.Order.Should().Be(1);
        _admin.Order.Should().Be(2);
    }

    [Fact]
    public async Task When_the_account_service_fails_the_same_request_can_be_replayed()
    {
        // Arrange
        _admin.Fail = true;
        var service = Service();
        var first = await CodeOfAsync(() => service.DeleteAsync(_user, new DeleteAccountRequest(true), true, CancellationToken.None));
        _admin.Fail = false;
        _store.Result = new AccountDeleted(0, 0, 0);

        // Act
        var second = await service.DeleteAsync(_user, new DeleteAccountRequest(true), true, CancellationToken.None);

        // Assert
        first.Should().Be("auth_unavailable");
        second.Should().Be(new AccountDeleted(0, 0, 0));
        _admin.Deleted.Should().Equal(_user);
    }

    [Fact]
    public void A_sign_in_of_a_few_minutes_ago_is_recent()
    {
        // Arrange
        var stamp = Now.AddMinutes(-3).ToUnixTimeSeconds();
        var user = Token($"{{\"method\":\"password\",\"timestamp\":{stamp}}}");

        // Act
        var recent = RecentSignIn.IsRecent(user, Now);

        // Assert
        recent.Should().BeTrue();
    }

    [Fact]
    public void An_old_sign_in_is_not_recent_even_if_a_newer_one_is_missing()
    {
        // Arrange
        var old = Now.AddHours(-2).ToUnixTimeSeconds();
        var user = Token($"{{\"method\":\"password\",\"timestamp\":{old}}}");

        // Act
        var recent = RecentSignIn.IsRecent(user, Now);

        // Assert
        recent.Should().BeFalse();
    }

    [Fact]
    public void The_most_recent_proof_counts_whatever_its_shape()
    {
        // Arrange
        var old = Now.AddHours(-5).ToUnixTimeSeconds();
        var fresh = Now.AddMinutes(-1).ToUnixTimeSeconds();
        var user = Token(
            $"[{{\"method\":\"password\",\"timestamp\":{old}}}]",
            $"{{\"method\":\"otp\",\"timestamp\":{fresh}}}");

        // Act
        var recent = RecentSignIn.IsRecent(user, Now);

        // Assert
        recent.Should().BeTrue();
    }

    [Fact]
    public void A_token_without_proof_or_with_garbage_is_not_recent()
    {
        // Act
        var none = RecentSignIn.IsRecent(Token(), Now);
        var garbage = RecentSignIn.IsRecent(Token("pas du json", "{\"timestamp\":\"hier\"}"), Now);
        var future = RecentSignIn.IsRecent(Token($"{{\"timestamp\":{Now.AddDays(1).ToUnixTimeSeconds()}}}"), Now);

        // Assert
        none.Should().BeFalse();
        garbage.Should().BeFalse();
        future.Should().BeFalse();
    }

    private sealed class Clock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class FakeStore : IAccountStore
    {
        public List<Guid> Deleted { get; } = [];

        public AccountDeleted Result { get; set; } = new(0, 0, 0);

        public int Order { get; private set; }

        public Task<AccountExport> ExportAsync(Guid userId, DateTimeOffset now, CancellationToken cancellationToken) =>
            Task.FromResult(new AccountExport(userId, now, [], [], [], [], [], [], [], [], []));

        public Task<AccountDeleted> DeleteAsync(Guid userId, CancellationToken cancellationToken)
        {
            Deleted.Add(userId);
            Order = 1;
            return Task.FromResult(Result);
        }
    }

    private sealed class FakeAdmin : ISupabaseAdmin
    {
        public List<Guid> Deleted { get; } = [];

        public bool Fail { get; set; }

        public int Order { get; private set; }

        public Task DeleteUserAsync(Guid userId, CancellationToken cancellationToken)
        {
            if (Fail)
            {
                throw new InvitationRequestException(502, "auth_unavailable", "x");
            }

            Deleted.Add(userId);
            Order = 2;
            return Task.CompletedTask;
        }
    }
}
