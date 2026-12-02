using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Pure English string lookup helper (no Unity Localization / OS locale dependency).
/// Falls back to the key if an entry is missing.
/// </summary>
public static class Loc
{
    private static readonly Dictionary<string, Dictionary<string, string>> Tables =
        new(StringComparer.Ordinal)
        {
            [LocTables.Login] = new(StringComparer.Ordinal)
            {
                [LocKeys.Login.Welcome] = "WELCOME TO THE FIRST PLAYTEST!",
                [LocKeys.Login.English] = "English",
            },
            [LocTables.DevConnect] = new(StringComparer.Ordinal)
            {
                [LocKeys.DevConnect.JoinGame] = "Join game",
                [LocKeys.DevConnect.UsernamePlaceholder] = "Username",
                [LocKeys.DevConnect.PasswordPlaceholder] = "Password",
                [LocKeys.DevConnect.EnterCredentials] = "Enter username and password.",
                [LocKeys.DevConnect.LoggingIn] = "Logging in...",
                [LocKeys.DevConnect.LoginFailed] = "Login failed.",
                [LocKeys.DevConnect.InvalidCredentials] = "Invalid credentials.",
            },
            [LocTables.MainMenu] = new(StringComparer.Ordinal)
            {
                [LocKeys.MainMenu.Welcome] = "Welcome",
                [LocKeys.MainMenu.WelcomeUser] = "Welcome, {0}!",
                [LocKeys.MainMenu.Profile] = "Profile",
                [LocKeys.MainMenu.Loadout] = "Loadout",
                [LocKeys.MainMenu.History] = "History",
                [LocKeys.MainMenu.Cancel] = "Cancel",
                [LocKeys.MainMenu.Vs] = "VS",
                [LocKeys.MainMenu.NoOngoingEvent] = "No ongoing event",
                [LocKeys.MainMenu.ProfileLoadFailed] = "Profile: failed to load.",
                [LocKeys.MainMenu.ProfileFormat] = "Level {0} | EXP {1}",
                [LocKeys.MainMenu.ProfileLevelFormat] = "Lv.{0}",
                [LocKeys.MainMenu.ProfileExpFormat] = "{0}/{1}",
                [LocKeys.MainMenu.ProfileGemsFormat] = "{0}",
                [LocKeys.MainMenu.ProfileUnitsFormat] = "{0}",
                [LocKeys.MainMenu.ProfileWeaponsFormat] = "{0}",
                [LocKeys.MainMenu.ProfileTrinketsFormat] = "{0}",
                [LocKeys.MainMenu.ProfileStoryFormat] = "Chapter {0} - Scene {1}",
                [LocKeys.MainMenu.ProfileStoryChapterDoneFormat] = "Chapter {0} Completed",
                [LocKeys.MainMenu.ProfileStoryUnavailable] = "Story unavailable",
                [LocKeys.Matchmaking.NotLoggedIn] = "Not logged in.",
                [LocKeys.Matchmaking.JoiningQueue] = "Joining queue...",
                [LocKeys.Matchmaking.AlreadyInMatch] = "Already in a match.",
                [LocKeys.Matchmaking.FailedJoinQueue] = "Failed to join queue.",
                [LocKeys.Matchmaking.FindingMatch] = "Finding match...",
                [LocKeys.Matchmaking.Cancelled] = "Cancelled.",
                [LocKeys.Matchmaking.MatchFoundFormat] = "Match Found!\n\n{0}\n {1} \n{2}\n\n{3}",
                [LocKeys.Matchmaking.LoadingGame] = "Loading game...",
            },
            [LocTables.ClientMatch] = new(StringComparer.Ordinal)
            {
                [LocKeys.ClientMatch.Cancel] = "CANCEL",
                [LocKeys.ClientMatch.Wait] = "WAIT",
                [LocKeys.ClientMatch.Overtime] = "Overtime",
                [LocKeys.ClientMatch.YourTurn] = "Your turn",
                [LocKeys.ClientMatch.YourTurnDecide] = "Your turn - Decide",
                [LocKeys.ClientMatch.EnemyTurn] = "Enemy turn",
                [LocKeys.ClientMatch.TimeFlowing] = "Time is flowing",
                [LocKeys.ClientMatch.Resolving] = "Resolving",
                [LocKeys.ClientMatch.SkillUsageFormat] = "Limit per instant: {0} | Total Limit: {1}",
                [LocKeys.ClientMatch.SpCostFormat] = "SP Cost: {0}",
                [LocKeys.ClientMatch.StepCostFormat] = "Step Cost: {0} (x{1})",
                [LocKeys.ClientMatch.UnitInfoFormat] = "{0}",
                [LocKeys.ClientMatch.TimerFormat] = "Timeleft : {0}s | Overtime : {1}s",
                [LocKeys.ClientMatch.InstantCounterFormat] = "{0}/{1}",
                [LocKeys.ClientMatch.Unlimited] = "\u221E",
                ["Loading_key"] = "Loading...",
            },
            [LocTables.MatchResult] = new(StringComparer.Ordinal)
            {
                [LocKeys.MatchResult.Result] = "Result",
                [LocKeys.MatchResult.Return] = "Return",
                [LocKeys.MatchResult.LoadFailed] = "Failed to load match result.",
                [LocKeys.MatchResult.DrawFormat] = "Draw.\n Instants: {0}",
                [LocKeys.MatchResult.InstantsFormat] = "Instants: {0}",
            },
            [LocTables.UnitConfig] = new(StringComparer.Ordinal)
            {
                [LocKeys.UnitConfig.Change] = "Change",
                [LocKeys.UnitConfig.Unequip] = "Unequip",
                [LocKeys.UnitConfig.Configure] = "Configure",
                [LocKeys.UnitConfig.Select] = "Select",
                [LocKeys.UnitConfig.Remove] = "Remove",
                [LocKeys.UnitConfig.EnterFormation] = "-> Enter formation",
                [LocKeys.UnitConfig.BackToUnitList] = "<-UnitList",
                [LocKeys.UnitConfig.Empty] = "Empty",
                [LocKeys.UnitConfig.Equipped] = "Equipped",
                [LocKeys.UnitConfig.Using] = "Using",
                [LocKeys.UnitConfig.TargetPatternFormat] = "Target Pattern ({0})",
                [LocKeys.UnitConfig.AoePatternFormat] = "Aoe Pattern ({0})",
                [LocKeys.UnitConfig.HpFormat] = "HP: {0}",
                [LocKeys.UnitConfig.SpFormat] = "SP: {0}",
                [LocKeys.UnitConfig.SpeedFormat] = "Speed: {0}",
                [LocKeys.UnitConfig.DmgPercentFormat] = "DMG%: {0}%",
                [LocKeys.UnitConfig.DmgReductionFormat] = "DMG Reduction%: {0}%",
                [LocKeys.UnitConfig.FailedLoadUnits] = "Failed to load units.",
            },
            [LocTables.UnitList] = new(StringComparer.Ordinal)
            {
                ["Select_key"] = "Select",
                ["Change_key"] = "Change",
                ["Configure_key"] = "Configure",
                ["Remove_key"] = "Remove",
                ["EnterFormation_key"] = "-> Enter formation",
            },
            [LocTables.Gacha] = new(StringComparer.Ordinal)
            {
                [LocKeys.Gacha.Result] = "Result",
                [LocKeys.Gacha.Close] = "Close",
                [LocKeys.Gacha.Confirm] = "Confirm",
                [LocKeys.Gacha.RatesDetail] = "Rates Detail",
                [LocKeys.Gacha.BannerDropRates] = "BANNER DROP RATES",
                [LocKeys.Gacha.RecruitmentResults] = "RECRUITMENT RESULTS",
                [LocKeys.Gacha.Notice] = "NOTICE",
                [LocKeys.Gacha.ConnectionError] = "Error: Failed to connect to server. Check your connection.",
                [LocKeys.Gacha.FetchBannersFailed] = "Error: Failed to retrieve active Gacha banners.",
                [LocKeys.Gacha.NoActiveBanners] = "There are currently no active summon banners.",
                [LocKeys.Gacha.FeaturedSuffix] = " (Featured)",
            },
            [LocTables.StoryIntro] = new(StringComparer.Ordinal)
            {
                [LocKeys.StoryIntro.YourName] = "YOUR NAME?",
                [LocKeys.StoryIntro.EnterTextPlaceholder] = "Enter text...",
                [LocKeys.StoryIntro.Confirm] = "CONFIRM",
            },
            [LocTables.Shared] = new(StringComparer.Ordinal)
            {
                [LocKeys.Shared.Loading] = "Loading...",
            },
        };

    public static string Get(string table, string key)
    {
        if (string.IsNullOrEmpty(table) || string.IsNullOrEmpty(key))
            return key ?? string.Empty;

        if (Tables.TryGetValue(table, out var entries) && entries.TryGetValue(key, out var value))
            return value;

        return key;
    }

    public static string Format(string table, string key, params object[] args)
    {
        var template = Get(table, key);
        try
        {
            return string.Format(template, args);
        }
        catch (FormatException)
        {
            Debug.LogWarning($"[Loc] Format failed for '{table}/{key}'");
            return template;
        }
    }
}
