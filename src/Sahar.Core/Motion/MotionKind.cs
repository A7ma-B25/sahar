namespace Sahar.Core.Motion;

/// <summary>The 25 v1 motions (13–25 in Plan 2), 26–37 since 0.8, 38–47 her heart's moves (0.22), 48–72 the 0.25 sheet moves.</summary>
public enum MotionKind
{
    Wander = 1, Hover = 2, PeekTaskbar = 3, EyesFollow = 4, Drag = 5, Throw = 6, LandAndSit = 7,
    SleepInCorner = 8, Wake = 9, FullscreenHide = 10, PerchWindow = 11, CelebrateLoop = 12,
    FollowCursor = 13, HideBehindWindow = 14, PlayWithMoon = 15, Curious = 16, Shy = 17,
    StartupEntry = 18, Goodbye = 19, HopIcons = 20, Dance = 21, Breathe = 22, Attention = 23,
    OrbitCursor = 24, NapOnIcon = 25,
    // 0.8: shake reactions and living moves.
    Dizzy = 26, Angry = 27, WalkTaskbar = 28, Stretch = 29, Yawn = 30, ScratchHead = 31, WatchYou = 32, TypeAlong = 33,
    HopWindows = 34, MoonToss = 35, ChaseButterfly = 36,
    // 0.9: a game moves her (not a move of her own; not in the show).
    Game = 37,
    // 0.22 heart: the owner's sheets M3 #70–74 and M4 #76–81 (M3 #73 is Shy 17 and #75 is Yawn 30, already built).
    Wiggle = 38, Sink = 39, Huff = 40, Twirl = 41, Shiver = 42, Hearts = 43, Laugh = 44, NodYes = 45, NodNo = 46, Sigh = 47,
    // 0.25 «حياتها»: the owner's sheets M2 #40, 43, 47; M3 #51–53, 57, 61, 63, 64; M4 #82, 84–89, 91–94, 96–99.
    HighFive = 48, Tickle = 49, LeanIn = 50, WindowPeek = 51, WindowTop = 52, WindowFollow = 53, TapWindow = 54,
    SweepTaskbar = 55, PeekStart = 56, ByClock = 57, Fetch = 58, Pose = 59, Letter = 60, RingBell = 61, Umbrella = 62,
    Charge = 63, BatteryOut = 64, Party = 65, Teleport = 66, Stardust = 67, Pulse = 68, MoonTrail = 69, Bow = 70,
    HeartStars = 71, Meditate = 72,
}

public enum Edge { Bottom, Top, Left, Right }
