using Godot;

namespace SnowDay;

/// <summary>Player preferences, saved to user://settings.cfg between sessions.</summary>
public static class Settings
{
	const string Path = "user://settings.cfg";

	/// <summary>Overall volume, 0..1 (applied to the Master bus).</summary>
	public static float Master = 0.6f;
	/// <summary>Wind, scraping, footsteps and thumps, 0..1.</summary>
	public static float Effects = 0.8f;
	/// <summary>The music box, 0..1.</summary>
	public static float Music = 0.6f;

	public static void Load()
	{
		var cfg = new ConfigFile();
		if (cfg.Load(Path) == Error.Ok)
		{
			Master = Clamp01((float)cfg.GetValue("audio", "master", Master));
			Effects = Clamp01((float)cfg.GetValue("audio", "effects", Effects));
			Music = Clamp01((float)cfg.GetValue("audio", "music", Music));
		}
		Apply();
	}

	public static void Save()
	{
		var cfg = new ConfigFile();
		cfg.SetValue("audio", "master", Master);
		cfg.SetValue("audio", "effects", Effects);
		cfg.SetValue("audio", "music", Music);
		cfg.Save(Path);
	}

	public static void Apply()
	{
		int bus = AudioServer.GetBusIndex("Master");
		AudioServer.SetBusMute(bus, Master <= 0.001f);
		// Perceptual curve: slider position squared feels even from quiet to loud.
		AudioServer.SetBusVolumeDb(bus, Mathf.LinearToDb(Mathf.Max(Master * Master, 0.0001f)));
	}

	static float Clamp01(float v) => Mathf.Clamp(v, 0f, 1f);
}
