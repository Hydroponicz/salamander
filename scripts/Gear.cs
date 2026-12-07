using Godot;

namespace SnowDay;

/// <summary>Everything about one shovel: its size, how it handles, and how it looks.</summary>
public sealed class ShovelSpec
{
	public string Id, Name, Blurb;
	public int Price;

	public float HalfWidth = 0.25f;   // half the blade's width (m)
	public float Length = 0.4f;       // depth of the scoop from back wall to front edge (m)
	public float WallHeight = 0.15f;  // height of the back wall (side walls are about half that)
	public float Capacity = 0.07f;    // m³ the scoop holds before it starts pushing a berm
	public float MaxPush = 0.22f;     // m³ it can push before snow spills off the ends
	public float EdgeBite = 0.02f;    // how far below the plate the edge scrapes (cleaner with steel)
	public float Throw = 1f;          // throw speed multiplier
	public float ChargeTime = 0.85f;  // seconds to a full wind-up
	public float Weight = 1f;         // how much a full scoop slows you down (1 = normal)

	public Color Blade = new(0.78f, 0.2f, 0.17f);
	public Color Shaft = new(0.62f, 0.42f, 0.24f);
	public bool SteelBlade;
}

/// <summary>A tool or bit of kit that improves every shovel, bought one level at a time.</summary>
public sealed class UpgradeSpec
{
	public string Id, Name;
	public string[] LevelBlurbs;
	public int[] Prices;
	public int MaxLevel => Prices.Length;
}

/// <summary>The hardware catalog: every shovel and upgrade you can buy.</summary>
public static class Gear
{
	public const string Starter = "trusty";
	public const string Gloves = "gloves", Wax = "wax", Boots = "boots";

	public static readonly ShovelSpec[] Shovels =
	{
		new()
		{
			Id = Starter, Name = "Trusty Plastic", Price = 0,
			Blurb = "The one that came with the house. Light and forgiving.",
		},
		new()
		{
			Id = "pusher", Name = "Wide Pusher", Price = 60,
			Blurb = "A broad, shallow blade for walking long clean lanes. Awkward to throw with.",
			HalfWidth = 0.4f, Length = 0.3f, WallHeight = 0.12f,
			Capacity = 0.055f, MaxPush = 0.42f, Throw = 0.78f, ChargeTime = 0.95f,
			Blade = new Color(0.2f, 0.42f, 0.78f), Shaft = new Color(0.2f, 0.2f, 0.22f),
		},
		new()
		{
			Id = "deep", Name = "Deep Scoop", Price = 90,
			Blurb = "Tall sides and a long scoop: carries nearly twice as much per throw.",
			HalfWidth = 0.27f, Length = 0.48f, WallHeight = 0.2f,
			Capacity = 0.13f, MaxPush = 0.24f, Throw = 1.05f, ChargeTime = 0.85f, Weight = 1.1f,
			Blade = new Color(0.27f, 0.58f, 0.36f),
		},
		new()
		{
			Id = "steel", Name = "Steel-Edged Classic", Price = 140,
			Blurb = "A sharp steel blade that scrapes right down to the pavement and throws far.",
			HalfWidth = 0.3f, Length = 0.44f, WallHeight = 0.15f,
			Capacity = 0.095f, MaxPush = 0.3f, EdgeBite = 0.035f, Throw = 1.18f, ChargeTime = 0.7f,
			Blade = new Color(0.66f, 0.69f, 0.74f), Shaft = new Color(0.45f, 0.29f, 0.17f), SteelBlade = true,
		},
		new()
		{
			Id = "sleigh", Name = "Sleigh Shovel", Price = 240,
			Blurb = "A huge sled-like scoop that moves mountains. Heavy when full, and best for short throws.",
			HalfWidth = 0.42f, Length = 0.6f, WallHeight = 0.22f,
			Capacity = 0.24f, MaxPush = 0.5f, Throw = 0.62f, ChargeTime = 1.15f, Weight = 1.35f,
			Blade = new Color(0.93f, 0.55f, 0.18f), Shaft = new Color(0.92f, 0.8f, 0.35f),
		},
	};

	public static readonly UpgradeSpec[] Upgrades =
	{
		new()
		{
			Id = Gloves, Name = "Work Gloves",
			Prices = new[] { 25, 50, 90 },
			LevelBlurbs = new[]
			{
				"A better grip: throws go further and wind up faster.",
				"Lined leather: even further, even quicker.",
				"Expert grip: the snow goes exactly where you want it.",
			},
		},
		new()
		{
			Id = Wax, Name = "Blade Wax",
			Prices = new[] { 30, 60 },
			LevelBlurbs = new[]
			{
				"Snow slides along the blade: pushing is easier and less spills off the ends.",
				"Ski wax: pushed snow glides along with barely any effort.",
			},
		},
		new()
		{
			Id = Boots, Name = "Winter Boots",
			Prices = new[] { 35, 70 },
			LevelBlurbs = new[]
			{
				"Grippy soles: deep snow slows you down less, and you walk a little quicker.",
				"Snow boots: wade through drifts like they're barely there.",
			},
		},
	};

	public static ShovelSpec Shovel(string id)
	{
		foreach (var s in Shovels)
			if (s.Id == id) return s;
		return Shovels[0];
	}

	public static UpgradeSpec Upgrade(string id)
	{
		foreach (var u in Upgrades)
			if (u.Id == id) return u;
		return null;
	}

	// What the upgrades do, in one place so the shovel and the player agree.
	public static float ThrowBonus => 1f + 0.08f * Progress.Level(Gloves);
	public static float ChargeBonus => 1f - 0.1f * Progress.Level(Gloves);
	public static float WaxGlide => 1f - 0.3f * Progress.Level(Wax);         // multiplies push drag and spill
	public static float DeepSnowDrag => 1f - 0.3f * Progress.Level(Boots);   // multiplies the deep-snow slowdown
	public static float WalkBonus => 1f + 0.06f * Progress.Level(Boots);
}
