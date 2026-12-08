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
		Settings.Load();
		Progress.Load();
		SetupEnvironment();

		_audio = new Ambience { Name = "Ambience" };
		AddChild(_audio);

		_field = new SnowField { Name = "SnowField" };
		AddChild(_field);

		WorldBuilder.Build(this);
		_field.SetSolids(WorldBuilder.Footprints);
		_field.Generate((int)GD.Randi());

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
		_hud.ResumeRequested += Resume;
		_hud.CatalogRequested += () => OpenCatalog(fromPause: true);
		_hud.CatalogClosed += CloseCatalog;
		if (OS.IsDebugBuild())
		{
			_hud.AddDebugMenu(_player, _field, NewSnowfall);
			_hud.DebugClosed += CloseDebug;
		}
		Progress.Changed += OnProgressChanged;
		_player.Shovel.Equip(Gear.Shovel(Progress.Equipped));
		_paidPercent = Mathf.FloorToInt(_field.ClearedFraction * 100f);
		_hud.SetPaused(true);
		GameState.Playing = false;
		Input.Singleton.JoyConnectionChanged += OnJoyConnectionChanged;
		if (Input.GetConnectedJoypads().Count > 0) SetControllerMode(true);

		DebugTools.Attach(this, _player, _field, _hud);
	}

	const int AllDevices = -1;

	static void SetupInput()
	{
		// Keyboard and mouse.
		AddKeys("move_forward", Key.W, Key.Up);
		AddKeys("move_back", Key.S, Key.Down);
		AddKeys("move_left", Key.A, Key.Left);
		AddKeys("move_right", Key.D, Key.Right);
		AddKeys("toss", Key.Space, Key.E);
		AddKeys("toggle_music", Key.M);
		AddKeys("new_snowfall", Key.N);
		AddKeys("catalog", Key.C, Key.Tab);
		AddKeys("debug_menu", Key.F1);
		AddKeys("pause", Key.Escape);
		AddKeys("volume_up", Key.Equal, Key.KpAdd);
		AddKeys("volume_down", Key.Minus, Key.KpSubtract);
		AddMouse("scrape", MouseButton.Left);
		AddMouse("toss", MouseButton.Right);

		// Gamepad (any connected controller).
		AddAxis("move_left", JoyAxis.LeftX, -1f);
		AddAxis("move_right", JoyAxis.LeftX, 1f);
		AddAxis("move_forward", JoyAxis.LeftY, -1f);
		AddAxis("move_back", JoyAxis.LeftY, 1f);
		AddAxis("look_left", JoyAxis.RightX, -1f);
		AddAxis("look_right", JoyAxis.RightX, 1f);
		AddAxis("look_up", JoyAxis.RightY, -1f);
		AddAxis("look_down", JoyAxis.RightY, 1f);
		AddAxis("scrape", JoyAxis.TriggerRight, 1f);
		AddButtons("scrape", JoyButton.LeftShoulder);
		AddButtons("toss", JoyButton.A, JoyButton.RightShoulder);
		AddButtons("toggle_music", JoyButton.Y);
		AddButtons("new_snowfall", JoyButton.Back);
		AddButtons("catalog", JoyButton.X);
		AddButtons("pause", JoyButton.Start);
		AddButtons("volume_up", JoyButton.DpadUp);
		AddButtons("volume_down", JoyButton.DpadDown);

		// Make sure menus can be driven with a controller too.
		EnsurePad("ui_accept", new InputEventJoypadButton { ButtonIndex = JoyButton.A, Device = AllDevices });
		EnsurePad("ui_cancel", new InputEventJoypadButton { ButtonIndex = JoyButton.B, Device = AllDevices });
		EnsurePad("ui_up", new InputEventJoypadButton { ButtonIndex = JoyButton.DpadUp, Device = AllDevices });
		EnsurePad("ui_down", new InputEventJoypadButton { ButtonIndex = JoyButton.DpadDown, Device = AllDevices });
		EnsurePad("ui_left", new InputEventJoypadButton { ButtonIndex = JoyButton.DpadLeft, Device = AllDevices });
		EnsurePad("ui_right", new InputEventJoypadButton { ButtonIndex = JoyButton.DpadRight, Device = AllDevices });
		EnsurePad("ui_up", new InputEventJoypadMotion { Axis = JoyAxis.LeftY, AxisValue = -1f, Device = AllDevices });
		EnsurePad("ui_down", new InputEventJoypadMotion { Axis = JoyAxis.LeftY, AxisValue = 1f, Device = AllDevices });
		EnsurePad("ui_left", new InputEventJoypadMotion { Axis = JoyAxis.LeftX, AxisValue = -1f, Device = AllDevices });
		EnsurePad("ui_right", new InputEventJoypadMotion { Axis = JoyAxis.LeftX, AxisValue = 1f, Device = AllDevices });

		foreach (var a in new[] { "move_left", "move_right", "move_forward", "move_back" })
			InputMap.ActionSetDeadzone(a, 0.2f);
		foreach (var a in new[] { "look_left", "look_right", "look_up", "look_down" })
			InputMap.ActionSetDeadzone(a, 0.15f);
		InputMap.ActionSetDeadzone("scrape", 0.25f);
	}

	static void Ensure(string action)
	{
		if (!InputMap.HasAction(action)) InputMap.AddAction(action);
	}

	/// <summary>Add a gamepad event to a built-in action unless it already responds to it.</summary>
	static void EnsurePad(string action, InputEvent ev)
	{
		Ensure(action);
		var probe = (InputEvent)ev.Duplicate();
		if (probe is InputEventJoypadButton b) b.Pressed = true;
		if (!InputMap.EventIsAction(probe, action)) InputMap.ActionAddEvent(action, ev);
	}

	static void AddKeys(string action, params Key[] keys)
	{
		Ensure(action);
		foreach (var k in keys) InputMap.ActionAddEvent(action, new InputEventKey { PhysicalKeycode = k });
	}

	static void AddMouse(string action, MouseButton button)
	{
		Ensure(action);
		InputMap.ActionAddEvent(action, new InputEventMouseButton { ButtonIndex = button });
	}

	static void AddButtons(string action, params JoyButton[] buttons)
	{
		Ensure(action);
		foreach (var b in buttons) InputMap.ActionAddEvent(action, new InputEventJoypadButton { ButtonIndex = b, Device = AllDevices });
	}

	static void AddAxis(string action, JoyAxis axis, float direction)
	{
		Ensure(action);
		InputMap.ActionAddEvent(action, new InputEventJoypadMotion { Axis = axis, AxisValue = direction, Device = AllDevices });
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

	/// <summary>Notice which kind of device the player is using, so hints and rumble can follow.</summary>
	public override void _Input(InputEvent e)
	{
		bool pad = e is InputEventJoypadButton { Pressed: true }
			|| (e is InputEventJoypadMotion m && Mathf.Abs(m.AxisValue) > 0.4f);
		bool desk = e is InputEventKey { Pressed: true }
			|| e is InputEventMouseButton { Pressed: true }
			|| (e is InputEventMouseMotion mm && mm.Relative.LengthSquared() > 9f);

		if (pad) GameState.ControllerDevice = e.Device;

		// Debug menu: F1, or click both sticks together on a controller.
		if (OS.IsDebugBuild() && !_hud.CatalogOpen)
		{
			bool combo = e is InputEventJoypadButton { Pressed: true } jb
				&& (jb.ButtonIndex == JoyButton.LeftStick && Input.IsJoyButtonPressed(jb.Device, JoyButton.RightStick)
					|| jb.ButtonIndex == JoyButton.RightStick && Input.IsJoyButtonPressed(jb.Device, JoyButton.LeftStick));
			if (combo || e.IsActionPressed("debug_menu"))
			{
				if (_hud.DebugOpen) CloseDebug();
				else OpenDebug();
				GetViewport().SetInputAsHandled();
				if (pad && !GameState.UsingController) SetControllerMode(true);
				return;
			}
		}
		if (pad && !GameState.UsingController) SetControllerMode(true);
		else if (desk && GameState.UsingController) SetControllerMode(false);
	}

	void SetControllerMode(bool controller)
	{
		GameState.UsingController = controller;
		_hud.SetControllerMode(controller);
	}

	void Resume()
	{
		GameState.Playing = true;
		Input.MouseMode = Input.MouseModeEnum.Captured;
		_hud.SetPaused(false);
		_hud.SetResumeLabel("Back outside");
		_hud.FadeHint();
		_player.Shovel.Hold(0.3f); // don't toss with the button that just un-paused
	}

	void Pause()
	{
		GameState.Playing = false;
		Input.MouseMode = Input.MouseModeEnum.Visible;
		_hud.SetPaused(true);
		Input.StopJoyVibration(GameState.ControllerDevice);
	}

	public override void _Notification(int what)
	{
		if (what == NotificationApplicationFocusOut && GameState.Playing) Pause();
	}

	void OnJoyConnectionChanged(long device, bool connected)
	{
		if (!connected && GameState.Playing && GameState.UsingController) Pause();
	}

	public override void _UnhandledInput(InputEvent e)
	{
		if (_hud.DebugOpen)
		{
			if (e.IsActionPressed("pause") || e.IsActionPressed("ui_cancel"))
			{
				CloseDebug();
				GetViewport().SetInputAsHandled();
			}
			return;
		}
		if (_hud.CatalogOpen)
		{
			if (e.IsActionPressed("pause") || e.IsActionPressed("ui_cancel") || e.IsActionPressed("catalog"))
			{
				CloseCatalog();
				GetViewport().SetInputAsHandled();
			}
			return;
		}
		if (!GameState.Playing)
		{
			// The pause card's button resumes too; these are the shortcuts (Esc / Start / B).
			if (e.IsActionPressed("pause") || e.IsActionPressed("ui_cancel"))
			{
				Resume();
				GetViewport().SetInputAsHandled();
			}
			return;
		}

		if (e.IsActionPressed("volume_up", true) || e.IsActionPressed("volume_down", true))
		{
			float step = e.IsActionPressed("volume_up", true) ? 0.1f : -0.1f;
			Settings.Master = Mathf.Clamp(Mathf.Snapped(Settings.Master + step, 0.05f), 0f, 1f);
			Settings.Apply();
			Settings.Save();
			_hud.ShowMessage($"Volume {Mathf.RoundToInt(Settings.Master * 100f)}%", 0.8f);
			GetViewport().SetInputAsHandled();
			return;
		}

		if (e.IsActionPressed("pause"))
		{
			Pause();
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
		else if (e.IsActionPressed("catalog"))
		{
			OpenCatalog(fromPause: false);
			GetViewport().SetInputAsHandled();
		}
	}

	bool _catalogFromPause;

	public void OpenCatalogForDebug() => OpenCatalog(fromPause: false);

	bool _debugFromPause;

	public void OpenDebug()
	{
		_debugFromPause = !GameState.Playing;
		GameState.Playing = false;
		Input.MouseMode = Input.MouseModeEnum.Visible;
		Input.StopJoyVibration(GameState.ControllerDevice);
		_hud.ShowDebug(true);
	}

	void CloseDebug()
	{
		_hud.ShowDebug(false);
		if (_debugFromPause) Pause();
		else Resume();
	}

	void OpenCatalog(bool fromPause)
	{
		_catalogFromPause = fromPause;
		GameState.Playing = false;
		Input.MouseMode = Input.MouseModeEnum.Visible;
		Input.StopJoyVibration(GameState.ControllerDevice);
		_hud.ShowCatalog(true);
	}

	void CloseCatalog()
	{
		_hud.ShowCatalog(false);
		if (_catalogFromPause) Pause();
		else Resume();
	}

	void OnProgressChanged()
	{
		var spec = Gear.Shovel(Progress.Equipped);
		if (_player.Shovel.Spec != spec) _player.Shovel.Equip(spec);
	}

	// Tips: a dollar for every percent of the job cleared (counted once per snowfall), and a
	// bonus from the neighbours when it's all done.
	const int CompletionTip = 25;
	int _paidPercent;

	void PayTips()
	{
		int pct = Mathf.FloorToInt(_field.ClearedFraction * 100f);
		if (pct <= _paidPercent) return;
		int earned = pct - _paidPercent;
		_paidPercent = pct;
		Progress.Earn(earned);
		_hud.ShowTip(earned);
	}

	void NewSnowfall()
	{
		_hud.WhiteOut(() =>
		{
			_morning++;
			_field.Generate((int)GD.Randi());
			_complete = false;
			_paidPercent = Mathf.FloorToInt(_field.ClearedFraction * 100f);
			_hud.ShowMessage($"Morning {_morning}.  More snow overnight.", 3f);
		});
	}

	public override void _Process(double delta)
	{
		// Snow falls around wherever you are.
		_snowfall.GlobalPosition = _player.GlobalPosition + new Vector3(0, 12f, 0);

		_hud.SetProgress(_field.ClearedFraction);
		_hud.SetLoad(_player.Shovel.LoadFraction, _player.Shovel.Load);

		PayTips();
		if (!_complete && _field.ClearedFraction >= 0.97f)
		{
			_complete = true;
			_audio.PlayFanfare();
			Progress.Earn(CompletionTip);
			_hud.ShowTip(CompletionTip);
			string next = GameState.UsingController ? "Back / View" : "N";
			string shop = GameState.UsingController ? "X" : "C";
			_hud.ShowMessage($"All clear!  The neighbours tipped you ${CompletionTip}.\n"
				+ $"Time for a hot cocoa.  {shop} for the catalog,  {next} for tomorrow's snowfall.", 0f);
		}
	}
}
