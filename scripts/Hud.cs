using Godot;

namespace SnowDay;

/// <summary>A quiet, unobtrusive overlay: progress, shovel load, hints and the pause card.</summary>
public partial class Hud : CanvasLayer
{
	Label _progressLabel;
	ProgressBar _progress;
	ProgressBar _load;
	Label _loadKg;
	Label _hint;
	Label _message;
	Control _pause;
	ColorRect _fade;
	Tween _messageTween;
	Tween _hintTween;
	Label _sub;
	Label _goal;
	bool _controller;
	Button _resume, _catalogButton;
	Label _tips;
	Tween _tipsTween;
	Catalog _catalog;
	DebugMenu _debug;

	/// <summary>True while the debug menu is open.</summary>
	public bool DebugOpen => _debug?.Visible ?? false;
	/// <summary>The debug menu was closed.</summary>
	public event System.Action DebugClosed;

	/// <summary>True while the hardware catalog is open.</summary>
	public bool CatalogOpen => _catalog.Visible;
	/// <summary>The pause card's catalog button was pressed.</summary>
	public event System.Action CatalogRequested;
	/// <summary>The catalog was closed.</summary>
	public event System.Action CatalogClosed;
	HSlider _masterSlider, _effectsSlider, _musicSlider;

	/// <summary>Raised when the player chooses to get back to shoveling.</summary>
	public event System.Action ResumeRequested;

	const string KeyboardHint = "WASD walk   ·   hold Left Mouse to lower the shovel   ·   hold Right Mouse to throw   ·   C catalog   ·   M music   ·   Esc pause";
	const string ControllerHint = "Left stick walk   ·   Right stick look   ·   hold RT to lower the shovel   ·   hold A / RB to throw   ·   X catalog   ·   Y music   ·   Start pause";

	internal static readonly Color Ink = new(0.97f, 0.97f, 1f);
	internal static readonly Color Accent = new(1f, 0.78f, 0.5f);

	public override void _Ready()
	{
		var root = new Control { MouseFilter = Control.MouseFilterEnum.Ignore };
		root.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		AddChild(root);

		// Crosshair dot.
		var dot = new ColorRect { Color = new Color(1, 1, 1, 0.55f), Size = new Vector2(4, 4), MouseFilter = Control.MouseFilterEnum.Ignore };
		dot.SetAnchorsPreset(Control.LayoutPreset.Center);
		dot.Position -= new Vector2(2, 2);
		root.AddChild(dot);

		// Progress card, top left.
		var card = new PanelContainer { Position = new Vector2(24, 22), MouseFilter = Control.MouseFilterEnum.Ignore };
		card.AddThemeStyleboxOverride("panel", Rounded(new Color(0.08f, 0.1f, 0.16f, 0.42f), 14, 16));
		root.AddChild(card);
		var col = new VBoxContainer();
		col.AddThemeConstantOverride("separation", 8);
		card.AddChild(col);
		_progressLabel = MakeLabel("Driveway  0%", 20, Ink);
		col.AddChild(_progressLabel);
		_progress = Bar(new Color(1, 1, 1, 0.15f), Accent, 260, 10);
		col.AddChild(_progress);
		var shovelRow = new HBoxContainer();
		shovelRow.AddThemeConstantOverride("separation", 10);
		shovelRow.AddChild(MakeLabel("Shovel", 15, new Color(Ink, 0.8f)));
		_load = Bar(new Color(1, 1, 1, 0.12f), new Color(0.82f, 0.9f, 1f), 190, 6);
		_load.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
		shovelRow.AddChild(_load);
		_loadKg = MakeLabel("", 14, new Color(Ink, 0.75f));
		_loadKg.CustomMinimumSize = new Vector2(46, 0);
		shovelRow.AddChild(_loadKg);
		col.AddChild(shovelRow);
		_tips = MakeLabel("", 15, new Color(Accent, 0.95f));
		col.AddChild(_tips);
		Progress.Changed += UpdateTips;
		UpdateTips();

		// Controls hint, bottom centre.
		_hint = MakeLabel(KeyboardHint, 16, new Color(Ink, 0.85f));
		_hint.HorizontalAlignment = HorizontalAlignment.Center;
		_hint.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.CenterBottom);
		_hint.GrowHorizontal = Control.GrowDirection.Both;
		_hint.Position += new Vector2(0, -44);
		root.AddChild(_hint);

		// Centre message.
		_message = MakeLabel("", 30, Ink);
		_message.HorizontalAlignment = HorizontalAlignment.Center;
		_message.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.CenterTop);
		_message.GrowHorizontal = Control.GrowDirection.Both;
		_message.Position += new Vector2(0, 120);
		_message.Modulate = new Color(1, 1, 1, 0);
		root.AddChild(_message);

		// Pause card: title, a big friendly button, and the sound sliders.
		_pause = new Control { MouseFilter = Control.MouseFilterEnum.Ignore };
		_pause.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		var dim = new ColorRect { Color = new Color(0.05f, 0.07f, 0.12f, 0.45f), MouseFilter = Control.MouseFilterEnum.Stop };
		dim.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		_pause.AddChild(dim);
		var center = new CenterContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
		center.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		_pause.AddChild(center);
		var panel = new PanelContainer();
		panel.AddThemeStyleboxOverride("panel", Rounded(new Color(0.08f, 0.1f, 0.16f, 0.72f), 22, 34));
		center.AddChild(panel);
		var pauseBox = new VBoxContainer { CustomMinimumSize = new Vector2(520, 0) };
		pauseBox.AddThemeConstantOverride("separation", 14);
		panel.AddChild(pauseBox);

		var title = MakeLabel("Snow Day", 54, Ink);
		title.HorizontalAlignment = HorizontalAlignment.Center;
		pauseBox.AddChild(title);
		_goal = MakeLabel("", 17, new Color(Ink, 0.8f));
		_goal.HorizontalAlignment = HorizontalAlignment.Center;
		pauseBox.AddChild(_goal);

		_resume = new Button { Text = "Step outside", CustomMinimumSize = new Vector2(0, 52) };
		StyleButton(_resume);
		_resume.Pressed += () => ResumeRequested?.Invoke();
		pauseBox.AddChild(_resume);
		_catalogButton = new Button { Text = "Hardware catalog", CustomMinimumSize = new Vector2(0, 44) };
		StyleButton(_catalogButton);
		_catalogButton.AddThemeFontSizeOverride("font_size", 19);
		_catalogButton.Pressed += () => CatalogRequested?.Invoke();
		pauseBox.AddChild(_catalogButton);

		pauseBox.AddChild(new Control { CustomMinimumSize = new Vector2(0, 4) });
		var soundTitle = MakeLabel("Sound", 20, Accent);
		pauseBox.AddChild(soundTitle);
		_masterSlider = AddSlider(pauseBox, "Volume", Settings.Master, v => Settings.Master = v);
		_effectsSlider = AddSlider(pauseBox, "Effects", Settings.Effects, v => Settings.Effects = v);
		_musicSlider = AddSlider(pauseBox, "Music", Settings.Music, v => Settings.Music = v);
		_sub = MakeLabel("", 15, new Color(Ink, 0.6f));
		_sub.HorizontalAlignment = HorizontalAlignment.Center;
		pauseBox.AddChild(_sub);

		// Explicit focus chain so a controller's d-pad / stick walks the menu predictably.
		Control[] order = { _resume, _catalogButton, _masterSlider, _effectsSlider, _musicSlider };
		for (int i = 0; i < order.Length; i++)
		{
			var prev = order[(i + order.Length - 1) % order.Length];
			var next = order[(i + 1) % order.Length];
			order[i].FocusNeighborTop = order[i].GetPathTo(prev);
			order[i].FocusNeighborBottom = order[i].GetPathTo(next);
			order[i].FocusPrevious = order[i].GetPathTo(prev);
			order[i].FocusNext = order[i].GetPathTo(next);
		}
		root.AddChild(_pause);

		_catalog = new Catalog { Visible = false };
		_catalog.Closed += () => CatalogClosed?.Invoke();
		root.AddChild(_catalog);

		SetControllerMode(GameState.UsingController);

		// Full-screen fade for new snowfalls.
		_fade = new ColorRect { Color = new Color(0.94f, 0.96f, 1f, 0f), MouseFilter = Control.MouseFilterEnum.Ignore };
		_fade.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		root.AddChild(_fade);
	}

	public void SetProgress(float fraction)
	{
		int pct = Mathf.FloorToInt(fraction * 100f);
		_progressLabel.Text = $"Driveway  {pct}%";
		_progress.Value = fraction * 100f;
	}

	public void SetLoad(float fraction, float kg)
	{
		_load.Value = fraction * 100f;
		_loadKg.Text = kg >= 0.5f ? $"{Mathf.RoundToInt(kg)} kg" : "";
	}

	public override void _ExitTree() => Progress.Changed -= UpdateTips;

	void UpdateTips() => _tips.Text = $"Tips  ${Progress.Money}";

	/// <summary>A little "+$n" flourish when the neighbours tip you.</summary>
	public void ShowTip(int amount)
	{
		UpdateTips();
		_tips.Text += $"   +${amount}";
		_tipsTween?.Kill();
		_tips.Scale = new Vector2(1.12f, 1.12f);
		_tipsTween = CreateTween();
		_tipsTween.TweenProperty(_tips, "scale", Vector2.One, 0.35).SetTrans(Tween.TransitionType.Back);
		_tipsTween.TweenInterval(1.2);
		_tipsTween.TweenCallback(Callable.From(UpdateTips));
	}

	/// <summary>Create the debug menu (debug builds only).</summary>
	public void AddDebugMenu(Player player, SnowField field, System.Action newSnowfall)
	{
		_debug = new DebugMenu { Visible = false, Player = player, Field = field, NewSnowfall = newSnowfall };
		_debug.Closed += () => DebugClosed?.Invoke();
		AddChild(_debug);
	}

	public void ShowDebug(bool open)
	{
		if (_debug == null) return;
		if (open)
		{
			_pause.Visible = false;
			_debug.Open();
		}
		else
		{
			_debug.Visible = false;
			GetViewport().GuiReleaseFocus();
		}
	}

	public void ShowCatalog(bool open)
	{
		if (open)
		{
			_pause.Visible = false;
			_catalog.Open();
		}
		else
		{
			_catalog.Visible = false;
			GetViewport().GuiReleaseFocus();
		}
	}

	public void SetPaused(bool paused)
	{
		_pause.Visible = paused;
		if (paused)
		{
			_masterSlider.SetValueNoSignal(Settings.Master * 100f);
			_effectsSlider.SetValueNoSignal(Settings.Effects * 100f);
			_musicSlider.SetValueNoSignal(Settings.Music * 100f);
			_resume.CallDeferred(Control.MethodName.GrabFocus);
		}
		else
		{
			GetViewport().GuiReleaseFocus();
		}
	}

	public void SetResumeLabel(string text) => _resume.Text = text;

	HSlider AddSlider(Container parent, string name, float value, System.Action<float> set)
	{
		var row = new HBoxContainer();
		row.AddThemeConstantOverride("separation", 16);
		parent.AddChild(row);
		var label = MakeLabel(name, 17, Ink);
		label.CustomMinimumSize = new Vector2(90, 0);
		row.AddChild(label);
		var slider = new HSlider
		{
			MinValue = 0,
			MaxValue = 100,
			Step = 5,
			Value = value * 100f,
			SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
			SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
			CustomMinimumSize = new Vector2(0, 24),
		};
		var track = Rounded(new Color(1, 1, 1, 0.16f), 4, 0);
		track.ContentMarginTop = track.ContentMarginBottom = 4;
		var fill = Rounded(Accent, 4, 0);
		fill.ContentMarginTop = fill.ContentMarginBottom = 4;
		var fillHot = Rounded(new Color(1f, 0.86f, 0.64f), 4, 0);
		fillHot.ContentMarginTop = fillHot.ContentMarginBottom = 4;
		slider.AddThemeStyleboxOverride("slider", track);
		slider.AddThemeStyleboxOverride("grabber_area", fill);
		slider.AddThemeStyleboxOverride("grabber_area_highlight", fillHot);
		var focus = Rounded(new Color(0, 0, 0, 0), 8, 0);
		focus.SetBorderWidthAll(2);
		focus.BorderColor = new Color(Accent, 0.9f);
		focus.SetExpandMarginAll(6);
		slider.AddThemeStyleboxOverride("focus", focus);
		row.AddChild(slider);
		var pct = MakeLabel($"{Mathf.RoundToInt(value * 100f)}%", 16, new Color(Ink, 0.8f));
		pct.CustomMinimumSize = new Vector2(54, 0);
		pct.HorizontalAlignment = HorizontalAlignment.Right;
		row.AddChild(pct);
		slider.ValueChanged += v =>
		{
			set((float)v / 100f);
			pct.Text = $"{Mathf.RoundToInt((float)v)}%";
			Settings.Apply();
			Settings.Save();
		};
		return slider;
	}

	internal static void StyleButton(Button b)
	{
		var normal = Rounded(new Color(1f, 0.78f, 0.5f, 0.9f), 14, 10);
		var hover = Rounded(new Color(1f, 0.85f, 0.62f, 1f), 14, 10);
		var pressed = Rounded(new Color(0.92f, 0.68f, 0.4f, 1f), 14, 10);
		var focus = Rounded(new Color(0, 0, 0, 0), 16, 0);
		focus.SetBorderWidthAll(3);
		focus.BorderColor = Colors.White;
		focus.SetExpandMarginAll(4);
		b.AddThemeStyleboxOverride("normal", normal);
		b.AddThemeStyleboxOverride("hover", hover);
		b.AddThemeStyleboxOverride("pressed", pressed);
		b.AddThemeStyleboxOverride("focus", focus);
		var ink = new Color(0.16f, 0.12f, 0.1f);
		foreach (var c in new[] { "font_color", "font_hover_color", "font_pressed_color", "font_focus_color" })
			b.AddThemeColorOverride(c, ink);
		b.AddThemeFontSizeOverride("font_size", 22);
	}

	public void FadeHint()
	{
		_hintTween?.Kill();
		_hint.Modulate = Colors.White;
		_hintTween = CreateTween();
		_hintTween.TweenInterval(12.0);
		_hintTween.TweenProperty(_hint, "modulate:a", 0.0f, 2.5);
	}

	/// <summary>Swap the on-screen prompts between keyboard/mouse and gamepad wording.</summary>
	public void SetControllerMode(bool controller)
	{
		bool changed = controller != _controller;
		_controller = controller;
		if (_hint == null) return;
		_hint.Text = controller ? ControllerHint : KeyboardHint;
		_sub.Text = controller
			? "D-pad to choose  ·  left/right to adjust  ·  B to go back outside"
			: "Esc to go back outside  ·  - / + adjust volume while playing";
		_goal.Text = "Clear the driveway, the front walk and the sidewalk.\nHold to wind up a throw, steer left or right to throw to the side.\nToss the snow onto the lawn.  "
			+ (controller ? "Back / View starts a fresh snowfall." : "N starts a fresh snowfall.");
		if (changed && !_pause.Visible) FadeHint(); // show the new prompts briefly
	}

	public void ShowMessage(string text, float hold = 4f)
	{
		_message.Text = text;
		_messageTween?.Kill();
		_messageTween = CreateTween();
		_messageTween.TweenProperty(_message, "modulate:a", 1.0f, 0.8);
		if (hold > 0f)
		{
			_messageTween.TweenInterval(hold);
			_messageTween.TweenProperty(_message, "modulate:a", 0.0f, 1.5);
		}
	}

	public void HideMessage()
	{
		_messageTween?.Kill();
		_messageTween = CreateTween();
		_messageTween.TweenProperty(_message, "modulate:a", 0.0f, 0.6);
	}

	/// <summary>Fade to white, run <paramref name="atPeak"/>, fade back.</summary>
	public void WhiteOut(System.Action atPeak)
	{
		var t = CreateTween();
		t.TweenProperty(_fade, "color:a", 1.0f, 0.9).SetTrans(Tween.TransitionType.Sine);
		t.TweenCallback(Callable.From(atPeak));
		t.TweenInterval(0.3);
		t.TweenProperty(_fade, "color:a", 0.0f, 1.6).SetTrans(Tween.TransitionType.Sine);
	}

	internal static Label MakeLabel(string text, int size, Color color) => new()
	{
		Text = text,
		MouseFilter = Control.MouseFilterEnum.Ignore,
		LabelSettings = new LabelSettings
		{
			FontSize = size,
			FontColor = color,
			ShadowColor = new Color(0, 0, 0, 0.35f),
			ShadowSize = 4,
			ShadowOffset = new Vector2(0, 2),
		},
	};

	static ProgressBar Bar(Color bg, Color fill, float width, float height)
	{
		var bar = new ProgressBar
		{
			ShowPercentage = false,
			CustomMinimumSize = new Vector2(width, height),
			MouseFilter = Control.MouseFilterEnum.Ignore,
		};
		bar.AddThemeStyleboxOverride("background", Rounded(bg, (int)(height / 2), 0));
		bar.AddThemeStyleboxOverride("fill", Rounded(fill, (int)(height / 2), 0));
		return bar;
	}

	internal static StyleBoxFlat Rounded(Color c, int radius, int margin)
	{
		var s = new StyleBoxFlat { BgColor = c };
		s.SetCornerRadiusAll(radius);
		s.SetContentMarginAll(margin);
		return s;
	}
}
