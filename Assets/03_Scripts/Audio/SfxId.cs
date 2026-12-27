/// <summary>
/// 효과음 이름표. 어떤 파일을 얼마나 크게 낼지는 <see cref="SfxBank"/> 에셋이 정한다.
/// 번호는 에셋에 저장되므로 바꾸지 않는다. 새 소리는 빈 번호에 더한다.
/// </summary>
public enum SfxId
{
    None = 0,

    // 문
    DoorWoodOpen = 10,
    DoorWoodClose = 11,
    DoorSteelOpen = 12,
    DoorSteelClose = 13,
    DoorLocked = 14,
    DoorUnlock = 15,
    DoorBashWood = 16,
    DoorBashSteel = 17,
    DoorBreakWood = 18,
    DoorBreakSteel = 19,
    DebrisWood = 20,

    // 금고
    VaultDial = 30,
    VaultUnlock = 31,
    VaultOpen = 32,

    // 물건
    PickupGeneric = 40,
    PickupMetal = 41,
    PickupGlass = 42,
    PickupCeramic = 43,
    PickupPaper = 44,
    PickupPlant = 45,
    ItemDropSoft = 46,
    ItemDropHard = 47,

    // 고양이의 발과 몸
    StepMarble = 60,
    StepWood = 61,
    StepCarpet = 62,
    StepConcrete = 63,
    StepDuct = 64,
    Jump = 65,
    Land = 66,
    ClawClimb = 67,
    BodyWhoosh = 68,
    CatHurt = 70,
    CatDeath = 71,
    CatMeow = 72,

    // K-9
    DogStep = 80,
    DogGrowl = 81,
    DogBark = 82,
    DogHowl = 83,
    DogBite = 84,
    DogSniff = 85,
    DogWhimper = 86,

    // 브루투스
    BrutusStep = 90,
    BrutusGrowl = 91,
    BrutusRoar = 92,

    // 장치
    LightSwitch = 100,
    SprinklerStart = 101,
    SprinklerLoop = 102,
    AlarmLoop = 103,
    PanelHumLoop = 104,
    PanelConnect = 105,
    KeyboardType = 106,
    AlarmStart = 107,

    // 화면(UI)
    UiClick = 120,
    UiHover = 121,
    UiOpen = 122,
    UiClose = 123,
    UiBack = 124,
    UiError = 125,
    UiSuccess = 126,
    UiBuy = 127,
    UiType = 128,

    // 무전
    RadioIn = 140,
    RadioOut = 141,
    RadioStaticLoop = 142,

    // 신호
    StingSuccess = 150,
    StingFail = 151,
    Heartbeat = 152,

    // 배경
    AmbMuseum = 160,
    AmbHeadquarters = 161,
    AmbVault = 162,
    AmbNightWind = 163,
    ClockTick = 164
}
