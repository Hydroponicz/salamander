using Godot;

namespace SnowDay;

/// <summary>
/// Optional command-line helpers for capturing screenshots and testing without a mouse.
/// Pass arguments after "--", for example:
///   godot -- --pose=-2.5,0,9,0,-0.3 --demo --screenshot=shot.png
/// </summary>
public partial class DebugTools : Node
{
	Player _player;
	SnowField _field;
	Hud _hud;
	string _shot;
	int _shotFrame = 120;
	bool _lookBack, _demo, _scrape, _toss, _title, _pad, _release, _scraps, _throw, _backoff, _catalog, _debugMenu, _padMenu;
	float _turn = 0.35f;
	float _charge = -1f, _side;
	int _frame;

	public static void Attach(Node parent, Player player, SnowField field, Hud hud)
	{
		var args = OS.GetCmdlineUserArgs();
		if (args.Length == 0) return;
		var tools = new DebugTools { _player = player, _field = field, _hud = hud, Name = "DebugTools" };
		// Test runs never touch the real save.
		Progress.SavePath = "user://debug_save.cfg";
		Progress.DebugReset(0);
		foreach (var a in args)
		{
			if (a.StartsWith("--screenshot=")) tools._shot = a.Substring(13);
			else if (a.StartsWith("--frames=")) tools._shotFrame = a.Substring(9).ToInt();
			else if (a == "--demo") tools._demo = true;
			else if (a == "--scraps") tools._scraps = true;
			else if (a == "--throw") tools._throw = true;
			else if (a == "--backoff") tools._backoff = true;
			else if (a.StartsWith("--money=")) Progress.DebugReset(a.Substring(8).ToInt());
			else if (a.StartsWith("--shovel="))
			{
				var spec = Gear.Shovel(a.Substring(9));
				Progress.Earn(spec.Price);
				Progress.BuyShovel(spec);
			}
			else if (a == "--catalog") tools._catalog = true;
			else if (a == "--debugmenu") tools._debugMenu = true;
			else if (a == "--padmenu") tools._padMenu = true;
			else if (a == "--scrape") tools._scrape = true;
			else if (a == "--toss") tools._toss = true;
			else if (a == "--title") tools._title = true;
			else if (a == "--pad") tools._pad = true;
			else if (a == "--release") tools._release = true;
			else if (a == "--lookback") tools._lookBack = true;
			else if (a.StartsWith("--turn=")) tools._turn = a.Substring(7).ToFloat();
			else if (a.StartsWith("--charge=")) tools._charge = a.Substring(9).ToFloat();
			else if (a.StartsWith("--side=")) tools._side = a.Substring(7).ToFloat();
			else if (a.StartsWith("--pose="))
			{
				var v = a.Substring(7).Split(',');
				player.Position = new Vector3(v[0].ToFloat(), v[1].ToFloat(), v[2].ToFloat());
				tools.CallDeferred(MethodName.ApplyLook, v[3].ToFloat(), v[4].ToFloat());
			}
		}
		parent.AddChild(tools);
	}

	void ApplyLook(float yaw, float pitch) => _player.SetLook(yaw, pitch);

	public override void _Process(double delta)
	{
		_frame++;
		if (_frame == 3)
		{
			if (!_pad) _hud.SetPaused(_title);
			if (_scrape) _player.Shovel.ForceScrape = true;
			if (_demo || _scraps) Demo();
			if (_catalog) GetParent().Call("OpenCatalogForDebug");
			if (_debugMenu) GetParent().Call("OpenDebug");
			if (_scraps) Scraps();
			if (_charge >= 0f)
			{
				_player.Shovel.DebugLoad(_player.Shovel.Capacity);
				_player.Shovel.ForceCharge = _charge;
				_player.Shovel.ForceSide = _side;
			}
		}
		if (_pad) SimulatePad();
		if (_padMenu) SimulatePadMenu();
		if (_toss && _frame % 40 == 20) _player.Shovel.DebugToss(_player.Shovel.Capacity);
		if (_shot != null && _frame == _shotFrame)
		{
			var img = GetViewport().GetTexture().GetImage();
			img.SavePng(_shot);
			GD.Print($"Saved screenshot to {_shot} (cleared {_field.ClearedFraction:P1}, shovel load {_player.Shovel.LoadFraction:P0}, blade touching snow: {_player.Shovel.InContact})");
			GetTree().Quit();
		}
	}

	/// <summary>
	/// Feed fake gamepad events through Godot's input pipeline: press A to start, then walk
	/// forward with the left stick, turn a little with the right stick and hold RT to scrape.
	/// </summary>
	void SimulatePad()
	{
		if (_frame == 5) Press(JoyButton.A, true);
		if (_frame == 6) Press(JoyButton.A, false);
		if (_frame == 10)
		{
			Axis(JoyAxis.LeftY, -1f);
			Axis(JoyAxis.TriggerRight, 1f);
			Axis(JoyAxis.RightX, _turn);
		}
		if (_frame == 40) Axis(JoyAxis.RightX, 0f);
		if (_backoff && _frame == 100) { Axis(JoyAxis.TriggerRight, 0f); Axis(JoyAxis.LeftY, 1f); }
		if (_backoff && _frame == 125) Axis(JoyAxis.LeftY, 0f);
		if (_backoff && _frame == 135) { _player.Shovel.DebugLoad(0f); Axis(JoyAxis.LeftY, -1f); Axis(JoyAxis.TriggerRight, 1f); }
		if (_backoff && _frame == 200) { Axis(JoyAxis.TriggerRight, 0f); Axis(JoyAxis.LeftY, 1f); }
		if (_backoff && _frame == 225) Axis(JoyAxis.LeftY, 0f);
		if (_backoff && (_frame == 130 || _frame == 290)) GD.Print($"wall strip depth: {_field.DepthAt(new Vector3(_player.GlobalPosition.X, 0, -7f)):F3} {_field.DepthAt(new Vector3(_player.GlobalPosition.X, 0, -6.9f)):F3} {_field.DepthAt(new Vector3(_player.GlobalPosition.X, 0, -6.8f)):F3} {_field.DepthAt(new Vector3(_player.GlobalPosition.X, 0, -6.6f)):F3} load={_player.Shovel.LoadFraction:P0}");
		if (_throw && _frame == 45) { Axis(JoyAxis.LeftY, -1f); Axis(JoyAxis.TriggerRight, 0f); Axis(JoyAxis.LeftX, 1f); Press(JoyButton.RightShoulder, true); }
		if (_throw && _frame == 85) { Press(JoyButton.RightShoulder, false); Axis(JoyAxis.LeftX, 0f); }
		if (_throw && _frame % 10 == 0 && _frame >= 40) GD.Print($"throw frame {_frame}: load={_player.Shovel.LoadFraction:P0} x={_player.GlobalPosition.X:F3} z={_player.GlobalPosition.Z:F3}");
		if (_shot != null && _frame == _shotFrame - 10) { Axis(JoyAxis.LeftY, 0f); if (_release || _lookBack) Axis(JoyAxis.TriggerRight, 0f); }
		if (_lookBack && _shot != null && _frame % 5 == 0)
		{
			float pz = _player.GlobalPosition.Z;
			var sb = new System.Text.StringBuilder($"profile frame {_frame} z={pz:F2} rows behind player-0.2/ahead-0.6/-1.0/-1.4:");
			foreach (float dz in new[] { 0.2f, -0.6f, -1.0f, -1.4f })
			{
				sb.Append("\n   ");
				for (int n = 0; n < 12; n++) sb.Append($" {_field.DepthAt(new Vector3(-3.0f + n * 0.1f, 0, pz + dz)) * 100f:F0}");
			}
			GD.Print(sb.ToString());
		}
		if (_lookBack && _shot != null && _frame == _shotFrame - 6) _player.SetLook(_player.Rotation.Y + Mathf.Pi, -0.5f);
		if (_frame % 30 == 0)
			GD.Print($"pad frame {_frame}: playing={GameState.Playing} controller={GameState.UsingController} pos={_player.GlobalPosition} load={_player.Shovel.LoadFraction:P0} cleared={_field.ClearedFraction:P1} scooped={_player.Shovel.StatScooped:F1}kg shoved={_player.Shovel.StatShoved:F1}kg load={_player.Shovel.Load:F1}kg push={_player.Shovel.PushMass:F1}kg total={_field.TotalMass():F1}kg");
	}

	/// <summary>
	/// Drive the debug menu with fake gamepad input: start, click both sticks, move down to the
	/// Wide Pusher, press A, add $100 on the way back up, then close with B.
	/// </summary>
	void SimulatePadMenu()
	{
		int[] downs = { 30, 36, 42, 48 };
		if (_frame == 5) Press(JoyButton.A, true);
		if (_frame == 6) Press(JoyButton.A, false);
		if (_frame == 20) Press(JoyButton.LeftStick, true);
		if (_frame == 21) Press(JoyButton.RightStick, true);
		if (_frame == 23) { Press(JoyButton.LeftStick, false); Press(JoyButton.RightStick, false); }
		foreach (int f in downs)
		{
			if (_frame == f) Press(JoyButton.DpadDown, true);
			if (_frame == f + 2) Press(JoyButton.DpadDown, false);
		}
		if (_frame == 56) Press(JoyButton.A, true);
		if (_frame == 58) Press(JoyButton.A, false);
		if (_frame == 64) GD.Print($"padmenu: open={_hud.DebugOpen} shovel={_player.Shovel.Spec.Name} money={Progress.Money} sandbox={Progress.Sandbox}");
		if (_frame == 70) Press(JoyButton.B, true);
		if (_frame == 72) Press(JoyButton.B, false);
		if (_frame == 80) GD.Print($"padmenu: open={_hud.DebugOpen} playing={GameState.Playing} shovel={_player.Shovel.Spec.Name}");
	}

	static void Press(JoyButton b, bool down) =>
		Input.ParseInputEvent(new InputEventJoypadButton { ButtonIndex = b, Pressed = down, Device = 0 });

	static void Axis(JoyAxis a, float v) =>
		Input.ParseInputEvent(new InputEventJoypadMotion { Axis = a, AxisValue = v, Device = 0 });

	/// <summary>Leave thin leftover bits of snow on the cleared part of the driveway.</summary>
	void Scraps()
	{
		var rng = new RandomNumberGenerator { Seed = 7 };
		for (int n = 0; n < 40; n++)
		{
			var p = new Vector3(rng.RandfRange(-4.2f, -1.3f), 0, rng.RandfRange(-2f, 6f));
			_field.Deposit(p, rng.RandfRange(0.2f, 0.8f), rng.RandfRange(0.1f, 0.2f));
		}
	}

	/// <summary>Shovel part of the driveway and throw the snow onto the lawn.</summary>
	void Demo()
	{
		var fwd = new Vector3(0, 0, -1);
		for (float x = -4.2f; x <= -2.4f; x += 0.55f)
		{
			float load = 0f;
			for (float z = 8.6f; z >= -2f; z -= 0.05f)
			{
				load += _field.Scrape(new Vector3(x, 0, z), fwd, 0.29f, 0.09f);
				if (load >= 10f)
				{
					_field.Deposit(new Vector3(-6.2f + GD.Randf() * 0.8f, 0, z), load, 0.26f);
					load = 0f;
				}
			}
		}
		for (float z = 5.9f; z >= 0f; z -= 0.05f)
			_field.Scrape(new Vector3(3f, 0, z), fwd, 0.29f, 0.09f);
	}
}
