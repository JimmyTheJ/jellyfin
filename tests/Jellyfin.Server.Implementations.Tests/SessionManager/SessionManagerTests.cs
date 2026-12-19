using System;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Data;
using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Database.Implementations.Enums;
using MediaBrowser.Controller;
using MediaBrowser.Controller.Configuration;
using MediaBrowser.Controller.Devices;
using MediaBrowser.Controller.Drawing;
using MediaBrowser.Controller.Dto;
using MediaBrowser.Controller.Events;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Net;
using MediaBrowser.Controller.Session;
using MediaBrowser.Model.Configuration;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.Session;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace Jellyfin.Server.Implementations.Tests.SessionManager;

public class SessionManagerTests
{
    [Theory]
    [InlineData("", typeof(ArgumentException))]
    [InlineData(null, typeof(ArgumentNullException))]
    public async Task GetAuthorizationToken_Should_ThrowException(string? deviceId, Type exceptionType)
    {
        await using var sessionManager = new Emby.Server.Implementations.Session.SessionManager(
            NullLogger<Emby.Server.Implementations.Session.SessionManager>.Instance,
            Mock.Of<IEventManager>(),
            Mock.Of<IUserDataManager>(),
            Mock.Of<IServerConfigurationManager>(),
            Mock.Of<ILibraryManager>(),
            Mock.Of<IUserManager>(),
            Mock.Of<IMusicManager>(),
            Mock.Of<IDtoService>(),
            Mock.Of<IImageProcessor>(),
            Mock.Of<IServerApplicationHost>(),
            Mock.Of<IDeviceManager>(),
            Mock.Of<IMediaSourceManager>(),
            Mock.Of<IHostApplicationLifetime>());

        await Assert.ThrowsAsync(exceptionType, () => sessionManager.GetAuthorizationToken(
            new User("test", "default", "default"),
            deviceId,
            "app_name",
            "0.0.0",
            "device_name"));
    }

    [Theory]
    [MemberData(nameof(AuthenticateNewSessionInternal_Exception_TestData))]
    public async Task AuthenticateNewSessionInternal_Should_ThrowException(AuthenticationRequest authenticationRequest, Type exceptionType)
    {
        await using var sessionManager = new Emby.Server.Implementations.Session.SessionManager(
            NullLogger<Emby.Server.Implementations.Session.SessionManager>.Instance,
            Mock.Of<IEventManager>(),
            Mock.Of<IUserDataManager>(),
            Mock.Of<IServerConfigurationManager>(),
            Mock.Of<ILibraryManager>(),
            Mock.Of<IUserManager>(),
            Mock.Of<IMusicManager>(),
            Mock.Of<IDtoService>(),
            Mock.Of<IImageProcessor>(),
            Mock.Of<IServerApplicationHost>(),
            Mock.Of<IDeviceManager>(),
            Mock.Of<IMediaSourceManager>(),
            Mock.Of<IHostApplicationLifetime>());

        await Assert.ThrowsAsync(exceptionType, () => sessionManager.AuthenticateNewSessionInternal(authenticationRequest, false));
    }

    public static TheoryData<AuthenticationRequest, Type> AuthenticateNewSessionInternal_Exception_TestData()
    {
        var data = new TheoryData<AuthenticationRequest, Type>
        {
            {
                new AuthenticationRequest { App = string.Empty, DeviceId = "device_id", DeviceName = "device_name", AppVersion = "app_version" },
                typeof(ArgumentException)
            },
            {
                new AuthenticationRequest { App = null, DeviceId = "device_id", DeviceName = "device_name", AppVersion = "app_version" },
                typeof(ArgumentNullException)
            },
            {
                new AuthenticationRequest { App = "app_name", DeviceId = string.Empty, DeviceName = "device_name", AppVersion = "app_version" },
                typeof(ArgumentException)
            },
            {
                new AuthenticationRequest { App = "app_name", DeviceId = null, DeviceName = "device_name", AppVersion = "app_version" },
                typeof(ArgumentNullException)
            },
            {
                new AuthenticationRequest { App = "app_name", DeviceId = "device_id", DeviceName = string.Empty, AppVersion = "app_version" },
                typeof(ArgumentException)
            },
            {
                new AuthenticationRequest { App = "app_name", DeviceId = "device_id", DeviceName = null, AppVersion = "app_version" },
                typeof(ArgumentNullException)
            },
            {
                new AuthenticationRequest { App = "app_name", DeviceId = "device_id", DeviceName = "device_name", AppVersion = string.Empty },
                typeof(ArgumentException)
            },
            {
                new AuthenticationRequest { App = "app_name", DeviceId = "device_id", DeviceName = "device_name", AppVersion = null },
                typeof(ArgumentNullException)
            }
        };

        return data;
    }

    [Fact]
    public async Task SendMessageCommand_Should_ThrowSecurityException_WhenControllingAnotherUsersSession()
    {
        var victim = new User("victim", "default", "default");
        var attacker = new User("attacker", "default", "default");
        await using var sessionManager = CreateSessionManager(victim, attacker);

        var victimSession = await LogSessionActivity(sessionManager, victim);
        var attackerSession = await LogSessionActivity(sessionManager, attacker);

        await Assert.ThrowsAsync<SecurityException>(() => sessionManager.SendMessageCommand(
            attackerSession.Id,
            victimSession.Id,
            new MessageCommand { Header = "Custom Message", Text = "test exploit!" },
            CancellationToken.None));
    }

    [Fact]
    public async Task SendMessageCommand_Should_Succeed_WhenAllowedToControlOtherUsers()
    {
        var victim = new User("victim", "default", "default");
        var attacker = new User("controller", "default", "default");
        attacker.SetPermission(PermissionKind.EnableRemoteControlOfOtherUsers, true);
        await using var sessionManager = CreateSessionManager(victim, attacker);

        var victimSession = await LogSessionActivity(sessionManager, victim);
        var controllingSession = await LogSessionActivity(sessionManager, attacker);

        await sessionManager.SendMessageCommand(
            controllingSession.Id,
            victimSession.Id,
            new MessageCommand { Header = "Custom Message", Text = "hello" },
            CancellationToken.None);
    }

    [Fact]
    public async Task LogSessionActivity_Should_NotReuseAnotherUsersSession()
    {
        var victim = new User("victim", "default", "default");
        var attacker = new User("attacker", "default", "default");
        await using var sessionManager = CreateSessionManager(victim, attacker);

        // Client name and device id are attacker controlled, so they must not identify a session on their own.
        var victimSession = await LogSessionActivity(sessionManager, victim);
        var attackerSession = await LogSessionActivity(sessionManager, attacker);

        Assert.NotEqual(victimSession.Id, attackerSession.Id);
        Assert.Equal(victim.Id, victimSession.UserId);
    }

    [Fact]
    public async Task AddAdditionalUser_Should_ThrowSecurityException_WhenAttachingAnotherUser()
    {
        var attacker = new User("attacker", "default", "default");
        var victim = new User("victim", "default", "default");
        await using var sessionManager = CreateSessionManager(victim, attacker);

        var attackerSession = await LogSessionActivity(sessionManager, attacker);

        Assert.Throws<SecurityException>(() => sessionManager.AddAdditionalUser(attackerSession.Id, attackerSession.Id, victim.Id));
    }

    [Fact]
    public async Task AddAdditionalUser_Should_Succeed_WhenCallerIsAdministrator()
    {
        var admin = new User("admin", "default", "default");
        admin.SetPermission(PermissionKind.IsAdministrator, true);
        var guest = new User("guest", "default", "default");
        await using var sessionManager = CreateSessionManager(admin, guest);

        var adminSession = await LogSessionActivity(sessionManager, admin);

        sessionManager.AddAdditionalUser(adminSession.Id, adminSession.Id, guest.Id);

        Assert.Contains(adminSession.AdditionalUsers, i => i.UserId.Equals(guest.Id));
    }

    [Fact]
    public async Task RemoveAdditionalUser_Should_ThrowSecurityException_WhenModifyingAnotherUsersSession()
    {
        var victim = new User("victim", "default", "default");
        var attacker = new User("attacker", "default", "default");
        await using var sessionManager = CreateSessionManager(victim, attacker);

        var victimSession = await LogSessionActivity(sessionManager, victim);
        var attackerSession = await LogSessionActivity(sessionManager, attacker);

        Assert.Throws<SecurityException>(() => sessionManager.RemoveAdditionalUser(attackerSession.Id, victimSession.Id, attacker.Id));
    }

    [Fact]
    public async Task ReportCapabilities_Should_ThrowSecurityException_WhenReportingForAnotherUsersSession()
    {
        var victim = new User("victim", "default", "default");
        var attacker = new User("attacker", "default", "default");
        await using var sessionManager = CreateSessionManager(victim, attacker);

        var victimSession = await LogSessionActivity(sessionManager, victim);
        var attackerSession = await LogSessionActivity(sessionManager, attacker);

        Assert.Throws<SecurityException>(() => sessionManager.ReportCapabilities(attackerSession.Id, victimSession.Id, new ClientCapabilities()));
    }

    [Fact]
    public async Task PlaybackProgress_ShouldUpdateQueueAndAudioNormalization()
    {
        var user = new User("viewer", "default", "default");
        await using var sessionManager = CreateSessionManager(user);
        var session = await LogSessionActivity(sessionManager, user);
        var item = new QueueItem { Id = Guid.NewGuid(), PlaylistItemId = "0" };

        await sessionManager.OnPlaybackProgress(new PlaybackProgressInfo
        {
            SessionId = session.Id,
            NowPlayingQueue = [item],
            AudioNormalizationMode = AudioNormalizationMode.Night,
            IsPaused = true
        });

        Assert.Equal(item, Assert.Single(session.NowPlayingQueue));
        Assert.Equal(AudioNormalizationMode.Night, session.PlayState.AudioNormalizationMode);
    }

    [Fact]
    public async Task AudioNormalizationCommand_ShouldRequireSupportedTargetAndPermission()
    {
        var viewer = new User("viewer", "default", "default");
        var other = new User("other", "default", "default");
        await using var sessionManager = CreateSessionManager(viewer, other);
        var target = await LogSessionActivity(sessionManager, viewer);
        var controller = await LogSessionActivity(sessionManager, other);
        var command = new GeneralCommand { Name = GeneralCommandType.SetAudioNormalizationMode };
        command.Arguments["Mode"] = "Night";

        await Assert.ThrowsAsync<ArgumentException>(() => sessionManager.SendGeneralCommand(target.Id, target.Id, command, CancellationToken.None));
        target.PlayState.AudioNormalizationMode = AudioNormalizationMode.Off;
        await Assert.ThrowsAsync<SecurityException>(() => sessionManager.SendGeneralCommand(controller.Id, target.Id, command, CancellationToken.None));
        await sessionManager.SendGeneralCommand(target.Id, target.Id, command, CancellationToken.None);
        command.Arguments["Mode"] = "invalid";
        await Assert.ThrowsAsync<ArgumentException>(() => sessionManager.SendGeneralCommand(target.Id, target.Id, command, CancellationToken.None));
    }

    [Fact]
    public async Task RemoteControl_ShouldAllowOwnAndSelectedAccountsOnly()
    {
        var personal = new User("personal", "default", "default");
        var family = new User("family", "default", "default");
        var other = new User("other", "default", "default");
        personal.SetPreference(PreferenceKind.RemoteControlUserIds, new[] { family.Id });
        await using var sessionManager = CreateSessionManager(personal, family, other);
        var personalSession = await LogSessionActivity(sessionManager, personal);
        var familySession = await LogSessionActivity(sessionManager, family);
        var otherSession = await LogSessionActivity(sessionManager, other);
        foreach (var session in new[] { personalSession, familySession, otherSession })
        {
            session.Capabilities = new ClientCapabilities { SupportsMediaControl = true };
            session.SessionControllers = [Mock.Of<ISessionController>(c => c.SupportsMediaControl && c.IsSessionActive)];
        }

        familySession.TranscodingInfo = new TranscodingInfo { HardwareAccelerationType = HardwareAccelerationType.nvenc };
        var visible = sessionManager.GetSessions(personal.Id, null!, null, personal.Id, false);
        Assert.Equal(2, visible.Count);
        Assert.Equal(HardwareAccelerationType.none, Assert.Single(visible, s => s.Id == familySession.Id).TranscodingInfo!.HardwareAccelerationType);
        Assert.Equal(HardwareAccelerationType.nvenc, familySession.TranscodingInfo.HardwareAccelerationType);
        Assert.Contains(visible, s => s.Id == personalSession.Id);
        Assert.Contains(visible, s => s.Id == familySession.Id);
        Assert.DoesNotContain(visible, s => s.Id == otherSession.Id);

        var command = new PlaystateRequest { Command = PlaystateCommand.Pause };
        await sessionManager.SendPlaystateCommand(personalSession.Id, personalSession.Id, command, CancellationToken.None);
        await sessionManager.SendPlaystateCommand(personalSession.Id, familySession.Id, command, CancellationToken.None);
        await Assert.ThrowsAsync<SecurityException>(() => sessionManager.SendPlaystateCommand(personalSession.Id, otherSession.Id, command, CancellationToken.None));
        await Assert.ThrowsAsync<SecurityException>(() => sessionManager.SendPlaystateCommand(familySession.Id, personalSession.Id, command, CancellationToken.None));
        await Assert.ThrowsAsync<SecurityException>(() => sessionManager.SendPlayCommand(personalSession.Id, otherSession.Id, new PlayRequest { ItemIds = [] }, CancellationToken.None));

        // Playback grants do not let a controller attach itself permanently or change capabilities.
        Assert.Throws<SecurityException>(() => sessionManager.AddAdditionalUser(personalSession.Id, familySession.Id, personal.Id));
        Assert.Throws<SecurityException>(() => sessionManager.ReportCapabilities(personalSession.Id, familySession.Id, new ClientCapabilities()));

        // Changing a policy immediately revokes a grant even for a previously discovered session.
        personal.SetPreference(PreferenceKind.RemoteControlUserIds, Array.Empty<Guid>());
        Assert.Single(sessionManager.GetSessions(personal.Id, null!, null, personal.Id, false));
        await Assert.ThrowsAsync<SecurityException>(() => sessionManager.SendPlaystateCommand(personalSession.Id, familySession.Id, command, CancellationToken.None));

        personal.SetPermission(PermissionKind.EnableRemoteControlOfOtherUsers, true);
        Assert.Equal(3, sessionManager.GetSessions(personal.Id, null!, null, personal.Id, false).Count);
        await sessionManager.SendPlaystateCommand(personalSession.Id, otherSession.Id, command, CancellationToken.None);
    }

    private static Emby.Server.Implementations.Session.SessionManager CreateSessionManager(params User[] users)
    {
        var userManager = new Mock<IUserManager>();
        var configuration = new Mock<IServerConfigurationManager>();
        configuration.SetupGet(i => i.Configuration).Returns(new ServerConfiguration());
        foreach (var user in users)
        {
            userManager.Setup(i => i.GetUserById(user.Id)).Returns(user);
        }

        return new Emby.Server.Implementations.Session.SessionManager(
            NullLogger<Emby.Server.Implementations.Session.SessionManager>.Instance,
            Mock.Of<IEventManager>(),
            Mock.Of<IUserDataManager>(),
            configuration.Object,
            Mock.Of<ILibraryManager>(),
            userManager.Object,
            Mock.Of<IMusicManager>(),
            Mock.Of<IDtoService>(),
            Mock.Of<IImageProcessor>(),
            Mock.Of<IServerApplicationHost>(),
            Mock.Of<IDeviceManager>(d => d.CanAccessDevice(It.IsAny<User>(), It.IsAny<string>())),
            Mock.Of<IMediaSourceManager>(),
            Mock.Of<IHostApplicationLifetime>());
    }

    // All sessions are logged with the same client and device id on purpose, those values are taken
    // from the request headers and are not bound to the access token of the calling user.
    private static Task<SessionInfo> LogSessionActivity(ISessionManager sessionManager, User user)
        => sessionManager.LogSessionActivity("Jellyfin Web", "1.0.0", "victim-tv-01", "device_name", "127.0.0.1", user);
}
