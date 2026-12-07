using Godot;

namespace SnowDay;

/// <summary>A quiet, unobtrusive overlay: progress, shovel load, hints and the pause card.</summary>
public partial class Hud : CanvasLayer
{
	Label _progressLabel;
	ProgressBar _progress;
	ProgressBar _load;
	Label _hint;
	Label _message;
	Control _pause;
	ColorRect _fade;
	Tween _messageTween;

	static readonly Color Ink = new(0.97f, 0.97f, 1f);
	static readonly Color Accent = new(1f, 0.78f, 0.5f);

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
		col.AddChild(shovelRow);

		// Controls hint, bottom centre.
		_hint = MakeLabel("WASD walk   ·   hold Left Mouse to scrape   ·   Right Mouse to toss   ·   M music   ·   Esc pause", 16, new Color(Ink, 0.85f));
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

		// Pause card.
		_pause = new Control { MouseFilter = Control.MouseFilterEnum.Ignore };
		_pause.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		var dim = new ColorRect { Color = new Color(0.05f, 0.07f, 0.12f, 0.45f), MouseFilter = Control.MouseFilterEnum.Ignore };
		dim.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		_pause.AddChild(dim);
		var pauseBox = new VBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
		pauseBox.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		pauseBox.AddThemeConstantOverride("separation", 12);
		_pause.AddChild(pauseBox);
		var title = MakeLabel("Snow Day", 54, Ink);
		title.HorizontalAlignment = HorizontalAlignment.Center;
		pauseBox.AddChild(title);
		var sub = MakeLabel("Click to step outside", 22, Accent);
		sub.HorizontalAlignment = HorizontalAlignment.Center;
		pauseBox.AddChild(sub);
		var keys = MakeLabel("Clear the driveway, the front walk and the sidewalk.\nToss the snow onto the lawn.  N starts a fresh snowfall.", 17, new Color(Ink, 0.8f));
		keys.HorizontalAlignment = HorizontalAlignment.Center;
		pauseBox.AddChild(keys);
		root.AddChild(_pause);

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

	public void SetLoad(float fraction) => _load.Value = fraction * 100f;

	public void SetPaused(bool paused) => _pause.Visible = paused;

	public void FadeHint()
	{
		var t = CreateTween();
		t.TweenInterval(12.0);
		t.TweenProperty(_hint, "modulate:a", 0.0f, 2.5);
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

	static Label MakeLabel(string text, int size, Color color) => new()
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

	static StyleBoxFlat Rounded(Color c, int radius, int margin)
	{
		var s = new StyleBoxFlat { BgColor = c };
		s.SetCornerRadiusAll(radius);
		s.SetContentMarginAll(margin);
		return s;
	}
}
