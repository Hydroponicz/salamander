using Godot;
using System.Collections.Generic;

namespace SnowDay;

/// <summary>
/// The hardware catalog: spend your tips on better shovels and upgrades, and pick which shovel
/// to take outside. Works with the mouse and with a controller (d-pad to move, A to buy, B to close).
/// </summary>
public partial class Catalog : Control
{
	/// <summary>Raised when the player closes the catalog.</summary>
	public event System.Action Closed;

	Label _wallet;
	Label _note;
	VBoxContainer _shovelList, _upgradeList;
	Button _close;
	Tween _noteTween;
	string _focusKey;   // which button to put the focus back on after a rebuild
	readonly Dictionary<string, Button> _buttons = new();

	static readonly Color Ink = Hud.Ink;
	static readonly Color Accent = Hud.Accent;
	static readonly Color Muted = new(0.97f, 0.97f, 1f, 0.62f);

	public override void _Ready()
	{
		SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
		MouseFilter = MouseFilterEnum.Ignore;

		var dim = new ColorRect { Color = new Color(0.05f, 0.07f, 0.12f, 0.55f), MouseFilter = MouseFilterEnum.Stop };
		dim.SetAnchorsPreset(LayoutPreset.FullRect);
		AddChild(dim);
		var center = new CenterContainer { MouseFilter = MouseFilterEnum.Ignore };
		center.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
		AddChild(center);

		var panel = new PanelContainer();
		panel.AddThemeStyleboxOverride("panel", Hud.Rounded(new Color(0.08f, 0.1f, 0.16f, 0.95f), 22, 28));
		center.AddChild(panel);
		var box = new VBoxContainer();
		box.AddThemeConstantOverride("separation", 12);
		panel.AddChild(box);

		var header = new HBoxContainer();
		box.AddChild(header);
		header.AddChild(Hud.MakeLabel("Hardware Catalog", 34, Ink));
		header.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });
		_wallet = Hud.MakeLabel("", 26, Accent);
		_wallet.SizeFlagsVertical = SizeFlags.ShrinkCenter;
		header.AddChild(_wallet);

		var sub = Hud.MakeLabel("Neighbours tip you as their driveway gets cleared, with a bonus when it's all done.", 15, Muted);
		box.AddChild(sub);

		var columns = new HBoxContainer();
		columns.AddThemeConstantOverride("separation", 22);
		box.AddChild(columns);
		_shovelList = Column(columns, "Shovels", 560);
		_upgradeList = Column(columns, "Upgrades", 430);

		var footer = new HBoxContainer();
		footer.AddThemeConstantOverride("separation", 16);
		box.AddChild(footer);
		_note = Hud.MakeLabel("", 17, Accent);
		_note.SizeFlagsHorizontal = SizeFlags.ExpandFill;
		_note.SizeFlagsVertical = SizeFlags.ShrinkCenter;
		_note.Modulate = new Color(1, 1, 1, 0);
		footer.AddChild(_note);
		_close = new Button { Text = "Done", CustomMinimumSize = new Vector2(150, 46) };
		Hud.StyleButton(_close);
		_close.Pressed += () => Closed?.Invoke();
		footer.AddChild(_close);

		Progress.Changed += Rebuild;
		Rebuild();
	}

	public override void _ExitTree() => Progress.Changed -= Rebuild;

	VBoxContainer Column(HBoxContainer parent, string title, float width)
	{
		var col = new VBoxContainer { CustomMinimumSize = new Vector2(width, 0) };
		col.AddThemeConstantOverride("separation", 8);
		parent.AddChild(col);
		col.AddChild(Hud.MakeLabel(title, 21, Accent));
		var scroll = new ScrollContainer
		{
			CustomMinimumSize = new Vector2(width, 520),
			HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
			FollowFocus = true,
		};
		col.AddChild(scroll);
		var list = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
		list.AddThemeConstantOverride("separation", 10);
		scroll.AddChild(list);
		return list;
	}

	/// <summary>Show the catalog and put the focus somewhere sensible for a controller.</summary>
	public void Open()
	{
		Visible = true;
		Rebuild();
		var first = _buttons.TryGetValue("shovel:" + Progress.Equipped, out var b) ? b : _close;
		first.CallDeferred(Control.MethodName.GrabFocus);
	}

	void Rebuild()
	{
		if (_wallet == null) return;
		var focused = GetViewport()?.GuiGetFocusOwner();
		foreach (var (key, button) in _buttons)
			if (button == focused) _focusKey = key;

		_wallet.Text = $"Tips  ${Progress.Money}";
		foreach (var c in _shovelList.GetChildren()) { _shovelList.RemoveChild(c); c.QueueFree(); }
		foreach (var c in _upgradeList.GetChildren()) { _upgradeList.RemoveChild(c); c.QueueFree(); }
		_buttons.Clear();

		foreach (var s in Gear.Shovels) _shovelList.AddChild(ShovelRow(s));
		foreach (var u in Gear.Upgrades) _upgradeList.AddChild(UpgradeRow(u));

		// Controller-friendly focus: up/down within a column, left/right across, and down to "Done".
		var left = new List<Button>();
		var right = new List<Button>();
		foreach (var s in Gear.Shovels) left.Add(_buttons["shovel:" + s.Id]);
		foreach (var u in Gear.Upgrades) right.Add(_buttons["upgrade:" + u.Id]);
		Chain(left, right);
		Chain(right, left);
		_close.FocusNeighborTop = _close.GetPathTo(right[^1]);
		_close.FocusNeighborLeft = _close.GetPathTo(left[^1]);

		if (Visible && _focusKey != null && _buttons.TryGetValue(_focusKey, out var again))
			again.CallDeferred(Control.MethodName.GrabFocus);
	}

	void Chain(List<Button> col, List<Button> other)
	{
		for (int i = 0; i < col.Count; i++)
		{
			var b = col[i];
			b.FocusNeighborTop = b.GetPathTo(i > 0 ? col[i - 1] : b);
			b.FocusNeighborBottom = b.GetPathTo(i < col.Count - 1 ? col[i + 1] : _close);
			var across = other[Mathf.Min(i, other.Count - 1)];
			b.FocusNeighborLeft = b.GetPathTo(across);
			b.FocusNeighborRight = b.GetPathTo(across);
		}
	}

	Control ShovelRow(ShovelSpec s)
	{
		bool owned = Progress.Owns(s.Id);
		bool equipped = Progress.Equipped == s.Id;
		var (card, body) = Card(equipped);

		var top = new HBoxContainer();
		top.AddThemeConstantOverride("separation", 12);
		body.AddChild(top);
		var swatch = new ColorRect { Color = s.Blade, CustomMinimumSize = new Vector2(14, 14), SizeFlagsVertical = SizeFlags.ShrinkCenter };
		top.AddChild(swatch);
		var name = Hud.MakeLabel(s.Name, 20, Ink);
		name.SizeFlagsHorizontal = SizeFlags.ExpandFill;
		top.AddChild(name);

		string label = equipped ? "In use" : owned ? "Use" : $"Buy  ${s.Price}";
		var button = ActionButton(label, equipped, !owned && Progress.Money < s.Price);
		button.Pressed += () =>
		{
			if (equipped) { Note($"You're already using the {s.Name}."); return; }
			if (owned) { Progress.Equip(s.Id); Note($"The {s.Name} it is."); return; }
			if (Progress.BuyShovel(s)) Note($"Bought the {s.Name}!  It's in your hands.");
			else Note($"Not enough tips yet: ${s.Price - Progress.Money} to go.");
		};
		_buttons["shovel:" + s.Id] = button;
		top.AddChild(button);

		var blurb = Hud.MakeLabel(s.Blurb, 14, Muted);
		blurb.AutowrapMode = TextServer.AutowrapMode.WordSmart;
		blurb.CustomMinimumSize = new Vector2(500, 0);
		body.AddChild(blurb);
		var stats = Hud.MakeLabel(
			$"Width {Pips(s.HalfWidth, 0.22f, 0.44f)}    Scoop {Pips(s.Capacity, 0.05f, 0.24f)}    "
			+ $"Push {Pips(s.MaxPush, 0.2f, 0.5f)}    Throw {Pips(s.Throw / s.ChargeTime, 0.5f, 1.7f)}", 14, new Color(Ink, 0.85f));
		body.AddChild(stats);
		return card;
	}

	Control UpgradeRow(UpgradeSpec u)
	{
		int level = Progress.Level(u.Id);
		int price = Progress.NextPrice(u);
		var (card, body) = Card(false);

		var top = new HBoxContainer();
		top.AddThemeConstantOverride("separation", 12);
		body.AddChild(top);
		var name = Hud.MakeLabel(u.Name, 20, Ink);
		top.AddChild(name);
		var pips = Hud.MakeLabel(new string('●', level) + new string('○', u.MaxLevel - level), 16, Accent);
		pips.SizeFlagsHorizontal = SizeFlags.ExpandFill;
		pips.SizeFlagsVertical = SizeFlags.ShrinkCenter;
		top.AddChild(pips);

		var button = ActionButton(price < 0 ? "All done" : $"Buy  ${price}", price < 0, price > Progress.Money);
		button.Pressed += () =>
		{
			if (price < 0) { Note($"Your {u.Name} can't get any better."); return; }
			if (Progress.BuyUpgrade(u)) Note($"{u.Name} upgraded!");
			else Note($"Not enough tips yet: ${price - Progress.Money} to go.");
		};
		_buttons["upgrade:" + u.Id] = button;
		top.AddChild(button);

		string text = price < 0 ? u.LevelBlurbs[^1] : u.LevelBlurbs[level];
		var blurb = Hud.MakeLabel((price < 0 ? "" : "Next: ") + text, 14, Muted);
		blurb.AutowrapMode = TextServer.AutowrapMode.WordSmart;
		blurb.CustomMinimumSize = new Vector2(380, 0);
		body.AddChild(blurb);
		return card;
	}

	static (PanelContainer, VBoxContainer) Card(bool highlight)
	{
		var card = new PanelContainer();
		var style = Hud.Rounded(new Color(1, 1, 1, highlight ? 0.12f : 0.06f), 14, 12);
		if (highlight)
		{
			style.SetBorderWidthAll(2);
			style.BorderColor = new Color(Accent, 0.8f);
		}
		card.AddThemeStyleboxOverride("panel", style);
		var body = new VBoxContainer();
		body.AddThemeConstantOverride("separation", 4);
		card.AddChild(body);
		return (card, body);
	}

	static Button ActionButton(string text, bool quiet, bool cantAfford)
	{
		var b = new Button { Text = text, CustomMinimumSize = new Vector2(128, 36) };
		Hud.StyleButton(b);
		b.AddThemeFontSizeOverride("font_size", 17);
		if (quiet || cantAfford) b.Modulate = new Color(1, 1, 1, quiet ? 0.55f : 0.7f);
		return b;
	}

	static string Pips(float value, float min, float max)
	{
		int n = Mathf.Clamp(Mathf.RoundToInt(1f + 4f * (value - min) / (max - min)), 1, 5);
		return new string('●', n) + new string('○', 5 - n);
	}

	void Note(string text)
	{
		_note.Text = text;
		_noteTween?.Kill();
		_note.Modulate = Colors.White;
		_noteTween = CreateTween();
		_noteTween.TweenInterval(2.5);
		_noteTween.TweenProperty(_note, "modulate:a", 0.0f, 0.8);
	}
}
