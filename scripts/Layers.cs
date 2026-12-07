namespace SnowDay;

/// <summary>Physics layer bits used by the game.</summary>
public static class Layers
{
	/// <summary>Solid things in the world: house, fences, trees, posts, the snowman.</summary>
	public const uint Props = 1u << 0;
	/// <summary>Invisible walls that keep the player in the yard (the shovel ignores these).</summary>
	public const uint Bounds = 1u << 1;
	/// <summary>The ground plane.</summary>
	public const uint Ground = 1u << 2;
	/// <summary>The player's body.</summary>
	public const uint Player = 1u << 3;
}
