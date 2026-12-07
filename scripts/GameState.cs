namespace SnowDay;

/// <summary>Shared, tiny bits of global state.</summary>
public static class GameState
{
	/// <summary>True while the player is in control (not on the title/pause card).</summary>
	public static bool Playing;

	/// <summary>True when the last meaningful input came from a gamepad.</summary>
	public static bool UsingController;

	/// <summary>The gamepad that was used last, for rumble.</summary>
	public static int ControllerDevice;
}
