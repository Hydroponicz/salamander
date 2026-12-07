using Godot;

namespace SnowDay;

/// <summary>Sets up the whole scene in code: input, lighting, the yard, the player and the HUD.</summary>
public partial class Main : Node3D
{
	SnowField _field;
	Player _player;
	Hud _hud;
	Ambience _audio;
	GpuParticles3D _snowfall;
	bool _complete;
	int _morning = 1;

	public override void _Ready()
	{
		SetupInput();
		SetupEnvironment();

		_audio = new Ambience { Name = "Ambience" };
		AddChild(_audio);

		_field = new SnowField { Name = "SnowField" };
		AddChild(_field);
		_field.Generate((int)GD.Randi());

		WorldBuilder.Build(this);

		_player = new Player
		{
			Name = "Player",
			Field = _field,
			Audio = _audio,
			Position = new Vector3(-2.5f, 0f, 10.2f),
		};
		AddChild(_player);

		_snowfall = Effects.Snowfall();
		AddChild(_snowfall);

		_hud = new Hud { Name = "Hud" };
		AddChild(_hud);
		_hud.SetPaused(true);

		DebugTools.Attach(this, _player, _field, _hud);
	}

	static void SetupInput()
	{
		AddKeys("move_forward", Key.W, Key.Up);
		AddKeys("move_back", Key.S, Key.Down);
		AddKeys("move_left", Key.A, Key.Left);
		AddKeys("move_right", Key.D, Key.Right);
		AddKeys("toss", Key.Space, Key.E);
		AddKeys("toggle_music", Key.M);
		AddKeys("new_snowfall", Key.N);
		AddKeys("pause", Key.Escape);
		AddMouse("scrape", MouseButton.Left);
		AddMouse("toss", MouseButton.Right);
	}

	static void AddKeys(string action, params Key[] keys)
	{
		if (!InputMap.HasAction(action)) InputMap.AddAction(action);
		foreach (var k in keys) InputMap.ActionAddEvent(action, new InputEventKey { PhysicalKeycode = k });
	}

	static void AddMouse(string action, MouseButton button)
	{
		if (!InputMap.HasAction(action)) InputMap.AddAction(action);
		InputMap.ActionAddEvent(action, new InputEventMouseButton { ButtonIndex = button });
	}

	void SetupEnvironment()
	{
		var sky = new ProceduralSkyMaterial
		{
			SkyTopColor = new Color(0.42f, 0.53f, 0.72f),
			SkyHorizonColor = new Color(0.93f, 0.82f, 0.78f),
			SkyCurve = 0.12f,
			GroundBottomColor = new Color(0.55f, 0.6f, 0.7f),
			GroundHorizonColor = new Color(0.9f, 0.84f, 0.82f),
			SunAngleMax = 40f,
			SunCurve = 0.08f,
		};
		var env = new Godot.Environment
		{
			BackgroundMode = Godot.Environment.BGMode.Sky,
			Sky = new Sky { SkyMaterial = sky },
			AmbientLightSource = Godot.Environment.AmbientSource.Sky,
			AmbientLightEnergy = 0.9f,
			TonemapMode = Godot.Environment.ToneMapper.Filmic,
			TonemapExposure = 0.95f,
			TonemapWhite = 6f,
			SsaoEnabled = true,
			SsaoRadius = 1.2f,
			SsaoIntensity = 1.6f,
			GlowEnabled = true,
			GlowIntensity = 0.6f,
			GlowBloom = 0.05f,
			GlowHdrThreshold = 1.1f,
			FogEnabled = true,
			FogLightColor = new Color(0.82f, 0.84f, 0.92f),
			FogDensity = 0.012f,
			FogSkyAffect = 0.35f,
			FogAerialPerspective = 0.3f,
			AdjustmentEnabled = true,
			AdjustmentSaturation = 1.05f,
		};
		AddChild(new WorldEnvironment { Environment = env });

		// Low morning sun behind light cloud.
		var sun = new DirectionalLight3D
		{
			LightColor = new Color(1f, 0.88f, 0.76f),
			LightEnergy = 0.95f,
			ShadowEnabled = true,
			ShadowBlur = 2.5f,
			DirectionalShadowMaxDistance = 60f,
			Rotation = new Vector3(Mathf.DegToRad(-24f), Mathf.DegToRad(-35f), 0f),
		};
		AddChild(sun);
	}

	public override void _UnhandledInput(InputEvent e)
	{
		if (e.IsActionPressed("pause") && Input.MouseMode == Input.MouseModeEnum.Captured)
		{
			Input.MouseMode = Input.MouseModeEnum.Visible;
			_hud.SetPaused(true);
			GetViewport().SetInputAsHandled();
		}
		else if (e is InputEventMouseButton { Pressed: true } && Input.MouseMode != Input.MouseModeEnum.Captured)
		{
			Input.MouseMode = Input.MouseModeEnum.Captured;
			_hud.SetPaused(false);
			_hud.FadeHint();
			GetViewport().SetInputAsHandled();
		}
		else if (e.IsActionPressed("toggle_music"))
		{
			_audio.MusicOn = !_audio.MusicOn;
			_hud.ShowMessage(_audio.MusicOn ? "Music on" : "Music off", 1f);
		}
		else if (e.IsActionPressed("new_snowfall"))
		{
			NewSnowfall();
		}
	}

	void NewSnowfall()
	{
		_hud.WhiteOut(() =>
		{
			_morning++;
			_field.Generate((int)GD.Randi());
			_complete = false;
			_hud.ShowMessage($"Morning {_morning}.  More snow overnight.", 3f);
		});
	}

	public override void _Process(double delta)
	{
		// Snow falls around wherever you are.
		_snowfall.GlobalPosition = _player.GlobalPosition + new Vector3(0, 12f, 0);

		_hud.SetProgress(_field.ClearedFraction);
		_hud.SetLoad(_player.Shovel.LoadFraction);

		if (!_complete && _field.ClearedFraction >= 0.97f)
		{
			_complete = true;
			_audio.PlayFanfare();
			_hud.ShowMessage("All clear.  Time for a hot cocoa.\nPress N for tomorrow's snowfall.", 0f);
		}
	}
}
