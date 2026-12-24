namespace Api.Data.Entities;

public enum DocumentVisibility : short
{
    Private = 0,
    Public = 1
}

public enum DocumentRole : short
{
    None = 0,
    Viewer = 1,
    Editor = 2
}

public enum EffectiveRole
{
    None = 0,
    Viewer = 1,
    Editor = 2,
    Owner = 3
}

