using PewPewBoomBoom.Core;

namespace PewPewBoomBoom.Tests;

public class AppSorterTests
{
    private static MixerSettings Sort(MixerSettings settings, params (string Key, string? Path)[] apps) =>
        AppSorter.Sort(settings, AppSessions.ByApp(apps.Select((a, i) => Build.Session(i + 1, a.Key, "s") with { AppPath = a.Path })));

    [Theory]
    [InlineData(@"C:\Program Files (x86)\Steam\steamapps\common\Some Game\bin\app.exe")]
    [InlineData(@"D:\SteamLibrary\SteamApps\Common\Some Game\app.exe")]
    [InlineData(@"C:\Program Files\Epic Games\SomeGame\app.exe")]
    [InlineData(@"D:\GOG Games\Some Game\app.exe")]
    [InlineData(@"C:\Program Files (x86)\GOG Galaxy\Games\Some Game\app.exe")]
    [InlineData(@"C:\Program Files (x86)\Ubisoft\Ubisoft Game Launcher\games\Some Game\app.exe")]
    [InlineData(@"C:\Program Files\EA Games\Some Game\app.exe")]
    [InlineData(@"C:\XboxGames\Some Game\Content\app.exe")]
    [InlineData(@"C:\Riot Games\Some Game\app.exe")]
    [InlineData(@"C:\Program Files (x86)\Some Game\_retail_\app.exe")]
    public void Games_go_to_game(string path) => Assert.Equal(ChannelId.Game, Sort(new MixerSettings(), ("app.exe", path)).ChannelFor("app.exe"));

    [Theory]
    [InlineData(@"C:\Program Files (x86)\Steam\steam.exe")]
    [InlineData(@"C:\Program Files (x86)\Steam\bin\cef\cef.win7x64\steamwebhelper.exe")]
    [InlineData(@"C:\Program Files (x86)\Epic Games\Launcher\Portal\Binaries\Win64\EpicGamesLauncher.exe")]
    [InlineData(@"C:\Riot Games\Riot Client\RiotClientServices.exe")]
    [InlineData(@"C:\Program Files\Mozilla Firefox\firefox.exe")]
    [InlineData(null)]
    public void Launchers_and_other_apps_stay_on_master(string? path)
    {
        var settings = new MixerSettings();
        Assert.Same(settings, Sort(settings, ("app.exe", path)));
    }

    [Theory]
    [InlineData("discord.exe")]
    [InlineData("teamspeak.exe")]
    [InlineData("mumble.exe")]
    public void Voice_apps_go_to_chat_wherever_they_are_installed(string key)
    {
        Assert.Equal(ChannelId.Chat, Sort(new MixerSettings(), (key, null)).ChannelFor(key));
        Assert.Equal(ChannelId.Chat, Sort(new MixerSettings(), (key, $@"D:\SteamLibrary\steamapps\common\Voice\{key}")).ChannelFor(key));
    }

    [Theory]
    [InlineData(ChannelId.Master)]
    [InlineData(ChannelId.Aux)]
    public void An_app_the_user_has_placed_stays_there(ChannelId channel)
    {
        var settings = SettingsEditor.PinApp(new MixerSettings(), "discord.exe", "Discord", channel);
        Assert.Same(settings, Sort(settings, ("discord.exe", null)));
    }

    [Fact]
    public void One_process_in_a_game_folder_is_enough() =>
        Assert.Equal(ChannelId.Game, Sort(new MixerSettings(), ("app.exe", null), ("app.exe", @"D:\GOG Games\A\app.exe")).ChannelFor("app.exe"));
}
