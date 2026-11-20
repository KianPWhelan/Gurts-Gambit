[System.Flags]
public enum Ability
{
    None = 0,
    Crouch = 1 << 0,
    Sprint = 1 << 1,
    DoubleJump = 1 << 2,
    Dash = 1 << 3,
    WallRun = 1 << 4,
    Dive = 1 << 5,
}