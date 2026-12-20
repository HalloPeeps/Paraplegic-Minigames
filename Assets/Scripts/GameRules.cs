public enum CardCategory
{
    Strategic,
    Restriction,
}


public enum CardKind
{

    Swap = 0,
    Draw = 1,
    Force = 2,
    Nullify = 3,
    Mulligan = 4,
    Curse = 5,
    NuhUh = 6,

    Blindness = 10,
    Deaf = 11,
    Schizophrenia = 12,
    Fingerless = 13,
    Scissorhands = 14,
    Tourettes = 15,
}

public static class CardKinds
{
    public static CardCategory CategoryOf(CardKind kind)
    {
        return (int)kind >= 10 ? CardCategory.Restriction : CardCategory.Strategic;
    }
}


public static class GameRules
{
    public const int StartingLives = 4;          
    public const int StartingHandSize = 3;
    public const int MaxHandSize = 6;
    public const int DrawPerRound = 2;           
    public const int CopiesPerCard = 2;          
    public const int MaxRestrictionsPerTurn = 2; 
    public const int LifeReturnThreshold = 3;    

    public static bool CanPlaceRestriction(int placedThisTurn, bool curseInEffect)
    {
        return curseInEffect || placedThisTurn < MaxRestrictionsPerTurn;
    }


    public static bool EarnsLife(int appliedRestrictions, bool failedMinigame)
    {
        return !failedMinigame && appliedRestrictions >= LifeReturnThreshold;
    }

    public static int CardsToDraw(int currentHandSize)
    {
        int room = MaxHandSize - currentHandSize;
        if (room < 0) room = 0;
        return DrawPerRound < room ? DrawPerRound : room;
    }
}


public static class CardLayout
{
    public const int ArtWidth = 500;
    public const int ArtHeight = 700;

    public const float HandWidth = 240f;
    public const float HandHeight = 336f;

    public const float TableWidth = 180f;
    public const float TableHeight = 252f;

    public const float PileWidth = 120f;
    public const float PileHeight = 168f;

    public const float HoverScale = 1.4f;   // a hovered or selected card grows by this much
}