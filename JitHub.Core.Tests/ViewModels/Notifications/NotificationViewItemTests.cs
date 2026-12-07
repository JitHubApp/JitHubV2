using System.ComponentModel;
using System.Globalization;
using JitHub.Core.Models.GitHub.Notifications;
using JitHub.Core.Models.GitHub.Repositories;
using JitHub.Core.Tests.TestSupport.Notifications;
using JitHub.Core.ViewModels.Notifications;
using Xunit;

namespace JitHub.Core.Tests.ViewModels.Notifications;

public sealed class NotificationViewItemTests
{
    private static readonly string[] ProjectionProperties =
    [
        nameof(NotificationViewItem.Thread),
        nameof(NotificationViewItem.StableKey),
        nameof(NotificationViewItem.Title),
        nameof(NotificationViewItem.RepositoryText),
        nameof(NotificationViewItem.TypeText),
        nameof(NotificationViewItem.ReasonText),
        nameof(NotificationViewItem.UpdatedText),
        nameof(NotificationViewItem.Glyph),
        nameof(NotificationViewItem.AutomationName),
        nameof(NotificationViewItem.ReadAutomationId),
        nameof(NotificationViewItem.MuteAutomationId),
        nameof(NotificationViewItem.SubscriptionAutomationId),
        nameof(NotificationViewItem.OpenMenuAutomationId),
        nameof(NotificationViewItem.ReadMenuAutomationId),
        nameof(NotificationViewItem.SubscriptionMenuAutomationId),
        nameof(NotificationViewItem.MuteMenuAutomationId)
    ];

    [Fact]
    public void Create_ShowsTheThreadAsRowText()
    {
        GitHubNotificationThread thread = NotificationTestData.Thread(
            "7",
            type: "PullRequest",
            title: "Fix the build",
            reason: "review_requested",
            repository: "octo/app");

        NotificationViewItem item = NotificationViewItem.Create(thread);

        Assert.Same(thread, item.Thread);
        Assert.Equal("7", item.StableKey);
        Assert.Equal("Fix the build", item.Title);
        Assert.Equal("octo/app", item.RepositoryText);
        Assert.Equal("Pull Request", item.TypeText);
        Assert.Equal("review requested", item.ReasonText);
        Assert.True(item.IsUnread);
        Assert.Equal("Fix the build, octo/app, unread", item.AutomationName);
        Assert.Equal("Mark as read", item.ReadActionLabel);
        Assert.True(item.IsActionEnabled);
    }

    [Fact]
    public void Create_UsesPlaceholdersForBlankThreadText()
    {
        NotificationViewItem item = NotificationViewItem.Create(
            NotificationTestData.Thread("1", unread: false, type: " ", title: string.Empty, reason: string.Empty));

        Assert.Equal("GitHub notification", item.Title);
        Assert.Equal("Thread", item.TypeText);
        Assert.Equal("Notification", item.ReasonText);
        Assert.Equal("", item.Glyph);
        Assert.Equal("GitHub notification, owner/repository, read", item.AutomationName);
    }

    [Theory]
    [InlineData("Issue", "Issue", "")]
    [InlineData("PullRequest", "Pull Request", "")]
    [InlineData("Commit", "Commit", "")]
    [InlineData("Release", "Release", "")]
    [InlineData("Discussion", "Discussion", "")]
    [InlineData("RepositoryVulnerabilityAlert", "Repository Vulnerability Alert", "")]
    public void SubjectType_PicksTheTypeTextAndGlyph(string type, string typeText, string glyph)
    {
        NotificationViewItem item = NotificationViewItem.Create(NotificationTestData.Thread("1", type: type));

        Assert.Equal(typeText, item.TypeText);
        Assert.Equal(glyph, item.Glyph);
    }

    [Fact]
    public void AutomationIds_ReplaceEveryCharacterThatIsNotALetterOrDigit()
    {
        NotificationViewItem item = NotificationViewItem.Create(NotificationTestData.Thread("12-ab/c d"));

        Assert.Equal("NotificationRead_12_ab_c_d", item.ReadAutomationId);
        Assert.Equal("NotificationMute_12_ab_c_d", item.MuteAutomationId);
        Assert.Equal("NotificationSubscription_12_ab_c_d", item.SubscriptionAutomationId);
        Assert.Equal("NotificationOpenMenu_12_ab_c_d", item.OpenMenuAutomationId);
        Assert.Equal("NotificationReadMenu_12_ab_c_d", item.ReadMenuAutomationId);
        Assert.Equal("NotificationSubscriptionMenu_12_ab_c_d", item.SubscriptionMenuAutomationId);
        Assert.Equal("NotificationMuteMenu_12_ab_c_d", item.MuteMenuAutomationId);
    }

    [Fact]
    public void ActionLabels_OfferToManageUntilTheSubscriptionIsKnown()
    {
        NotificationViewItem item = NotificationViewItem.Create(NotificationTestData.Thread("1"));

        Assert.False(item.IsSubscriptionStateKnown);
        Assert.Equal("Manage following", item.SubscriptionActionLabel);
        Assert.Equal("Manage muting", item.MuteActionLabel);
        Assert.Equal("", item.SubscriptionGlyph);
    }

    [Theory]
    [InlineData(true, false, "Unsubscribe from thread", "Mute thread", "")]
    [InlineData(false, false, "Follow thread", "Mute thread", "")]
    [InlineData(false, true, "Follow thread", "Unmute thread", "")]
    [InlineData(true, true, "Unsubscribe from thread", "Unmute thread", "")]
    public void ApplySubscription_LabelsTheActionsFromTheReturnedState(
        bool subscribed,
        bool ignored,
        string subscriptionLabel,
        string muteLabel,
        string subscriptionGlyph)
    {
        NotificationViewItem item = NotificationViewItem.Create(NotificationTestData.Thread("1"));

        item.ApplySubscription(NotificationTestData.Subscription(subscribed, ignored));

        Assert.True(item.IsSubscriptionStateKnown);
        Assert.Equal(subscribed, item.IsSubscribed);
        Assert.Equal(ignored, item.IsMuted);
        Assert.Equal(subscriptionLabel, item.SubscriptionActionLabel);
        Assert.Equal(muteLabel, item.MuteActionLabel);
        Assert.Equal(subscriptionGlyph, item.SubscriptionGlyph);
    }

    [Fact]
    public void ApplySubscription_RaisesEachLabelBeforeItsState()
    {
        NotificationViewItem item = NotificationViewItem.Create(NotificationTestData.Thread("1"));
        List<string> changes = RecordChanges(item);

        item.ApplySubscription(NotificationTestData.Subscription(subscribed: true, ignored: true));

        Assert.Equal(
            [
                "SubscriptionActionLabel", "SubscriptionGlyph", "IsSubscribed",
                "MuteActionLabel", "IsMuted",
                "SubscriptionActionLabel", "MuteActionLabel", "IsSubscriptionStateKnown"
            ],
            changes);
    }

    [Fact]
    public void ApplySubscription_RejectsNull()
    {
        NotificationViewItem item = NotificationViewItem.Create(NotificationTestData.Thread("1"));

        Assert.Throws<ArgumentNullException>(() => item.ApplySubscription(null!));
    }

    [Fact]
    public void ApplyThread_WithTheSameProjection_KeepsTheNewThreadQuietly()
    {
        GitHubNotificationThread original = NotificationTestData.Thread("1");
        NotificationViewItem item = NotificationViewItem.Create(original);
        List<string> changes = RecordChanges(item);
        GitHubNotificationThread copy = Copy(original);
        copy.LastReadAt = DateTimeOffset.UtcNow;
        copy.Url = "https://api.github.com/notifications/threads/1";
        copy.Subject.LatestCommentUrl = "https://api.github.com/comments/2";

        bool changed = item.ApplyThread(copy);

        Assert.False(changed);
        Assert.Same(copy, item.Thread);
        Assert.Empty(changes);
    }

    [Theory]
    [InlineData("id")]
    [InlineData("updated")]
    [InlineData("reason")]
    [InlineData("title")]
    [InlineData("type")]
    [InlineData("url")]
    [InlineData("repository")]
    public void ApplyThread_WithANewProjection_RaisesEveryProjectedProperty(string field)
    {
        GitHubNotificationThread original = NotificationTestData.Thread("1");
        NotificationViewItem item = NotificationViewItem.Create(original);
        List<string> changes = RecordChanges(item);
        GitHubNotificationThread copy = Copy(original);
        Change(copy, field);

        bool changed = item.ApplyThread(copy);

        Assert.True(changed);
        Assert.Same(copy, item.Thread);
        Assert.Equal(ProjectionProperties, changes);
    }

    [Fact]
    public void ApplyThread_WithANewReadState_RaisesTheReadStateThenTheProjection()
    {
        GitHubNotificationThread original = NotificationTestData.Thread("1");
        NotificationViewItem item = NotificationViewItem.Create(original);
        List<string> changes = RecordChanges(item);
        GitHubNotificationThread copy = Copy(original);
        copy.Unread = false;

        bool changed = item.ApplyThread(copy);

        Assert.True(changed);
        Assert.False(item.IsUnread);
        Assert.Equal(["AutomationName", "IsUnread", .. ProjectionProperties], changes);
    }

    [Fact]
    public void IsUnread_WritesThroughToTheThreadAndRenamesTheRow()
    {
        NotificationViewItem item = NotificationViewItem.Create(NotificationTestData.Thread("1"));
        List<string> changes = RecordChanges(item);

        item.IsUnread = false;

        Assert.False(item.Thread.Unread);
        Assert.Equal("Notification 1, owner/repository, read", item.AutomationName);
        Assert.Equal(["AutomationName", "IsUnread"], changes);
    }

    [Fact]
    public void IsBusy_DisablesTheRowActions()
    {
        NotificationViewItem item = NotificationViewItem.Create(NotificationTestData.Thread("1"));
        List<string> changes = RecordChanges(item);

        item.IsBusy = true;

        Assert.False(item.IsActionEnabled);
        Assert.Equal(["IsActionEnabled", "IsBusy"], changes);
    }

    [Fact]
    public void UpdatedText_IsEmptyWithoutAnUpdateTime()
    {
        GitHubNotificationThread thread = NotificationTestData.Thread("1");
        thread.UpdatedAt = null;

        Assert.Equal(string.Empty, NotificationViewItem.Create(thread).UpdatedText);
    }

    [Theory]
    [InlineData(0.2, "just now")]
    [InlineData(5, "5m ago")]
    [InlineData(180, "3h ago")]
    [InlineData(2 * 24 * 60, "2d ago")]
    [InlineData(29 * 24 * 60, "29d ago")]
    public void UpdatedText_SaysHowLongAgo(double minutesAgo, string expected)
    {
        GitHubNotificationThread thread = NotificationTestData.Thread("1");
        thread.UpdatedAt = DateTimeOffset.UtcNow.AddMinutes(-minutesAgo);

        Assert.Equal(expected, NotificationViewItem.Create(thread).UpdatedText);
    }

    [Fact]
    public void UpdatedText_ShowsTheDateAfterThirtyDays()
    {
        GitHubNotificationThread thread = NotificationTestData.Thread("1");
        DateTimeOffset updated = DateTimeOffset.UtcNow.AddDays(-45);
        thread.UpdatedAt = updated;

        Assert.Equal(
            updated.ToLocalTime().ToString("MMM d, yyyy", CultureInfo.CurrentCulture),
            NotificationViewItem.Create(thread).UpdatedText);
    }

    private static List<string> RecordChanges(INotifyPropertyChanged source)
    {
        List<string> changes = [];
        source.PropertyChanged += (_, args) => changes.Add(args.PropertyName ?? string.Empty);
        return changes;
    }

    private static GitHubNotificationThread Copy(GitHubNotificationThread thread) => new()
    {
        Id = thread.Id,
        Unread = thread.Unread,
        Reason = thread.Reason,
        UpdatedAt = thread.UpdatedAt,
        Subject = new GitHubNotificationSubject
        {
            Title = thread.Subject.Title,
            Type = thread.Subject.Type,
            Url = thread.Subject.Url
        },
        Repository = new GitHubRepository { FullName = thread.Repository.FullName }
    };

    private static void Change(GitHubNotificationThread thread, string field)
    {
        switch (field)
        {
            case "id":
                thread.Id = "2";
                break;
            case "updated":
                thread.UpdatedAt = thread.UpdatedAt!.Value.AddMinutes(-1);
                break;
            case "reason":
                thread.Reason = "mention";
                break;
            case "title":
                thread.Subject.Title = "Renamed";
                break;
            case "type":
                thread.Subject.Type = "PullRequest";
                break;
            case "url":
                thread.Subject.Url = "https://api.github.com/repos/owner/repository/issues/1";
                break;
            case "repository":
                thread.Repository.FullName = "owner/other";
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(field), field, "Unknown thread field.");
        }
    }
}
