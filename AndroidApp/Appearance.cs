using System.IO.Compression;
using Android.Content.Res;
using Android.Graphics;
using Android.Graphics.Drawables;
using Android.Views;
using Android.Widget;
using PKHeX.Core;
using PKHeX.Drawing.PokeSprite;
using PocketEditor;
using Orientation = Android.Widget.Orientation;
using Resource = AndroidApp.Resource;

namespace PocketAndroid;

public sealed partial class MainActivity
{
    static readonly Color Ink = Color.Rgb(39, 34, 35), Muted = Color.Rgb(99, 87, 88),
        Accent = Color.Rgb(180, 30, 44), Paper = Color.Rgb(251, 249, 248),
        Line = Color.Rgb(226, 216, 215), Tint = Color.Rgb(255, 232, 232);
    LinearLayout footer = null!;
    ZipArchive? portraits;
    readonly Dictionary<string, Bitmap> images = new();

    GradientDrawable Shape(Color fill, int radius, Color? border = null)
    {
        var bg = new GradientDrawable(); bg.SetColor(fill); bg.SetCornerRadius(Dp(radius));
        if (border.HasValue) bg.SetStroke(Dp(1), border.Value);
        return bg;
    }
    LinearLayout Stack() => new(this) { Orientation = Orientation.Vertical };
    LinearLayout Row(LinearLayout parent)
    {
        var row = new LinearLayout(this) { Orientation = Orientation.Horizontal };
        row.SetGravity(GravityFlags.CenterVertical);
        parent.AddView(row);
        return row;
    }
    void Pad(View v, int h, int vert) => v.SetPadding(Dp(h), Dp(vert), Dp(h), Dp(vert));
    void Space(LinearLayout parent, int size)
    {
        if (parent.Orientation == Orientation.Horizontal) parent.AddView(new Space(this), Dp(size), 1);
        else parent.AddView(new Space(this), 1, Dp(size));
    }
    TextView Text(string value, int size, Color color, bool bold = false)
    {
        var v = new TextView(this) { Text = value, TextSize = size };
        v.SetTextColor(color);
        if (bold) v.SetTypeface(Typeface.Create("sans-serif-medium", TypefaceStyle.Normal), TypefaceStyle.Normal);
        return v;
    }
    static LinearLayout.LayoutParams Weight() => new(0, -2, 1);
    void Touch(View v, Action action, Drawable background)
    {
        v.Background = new RippleDrawable(ColorStateList.ValueOf(Color.Argb(35, 183, 36, 48)), background, null);
        v.Focusable = true;
        v.Click += (_, _) => Guard(action);
    }
    Button ButtonFor(string caption, Action action, bool primary = false)
    {
        var btn = new Button(this) { Text = caption, TextSize = 15 };
        btn.SetAllCaps(false); btn.StateListAnimator = null;
        btn.SetTextColor(primary ? Color.White : Accent);
        btn.SetMinimumHeight(Dp(48)); btn.SetMinimumWidth(0); btn.SetMinWidth(0);
        Touch(btn, action, Shape(primary ? Accent : Color.White, 13, primary ? null : Line));
        Pad(btn, 9, 6); return btn;
    }

    void BeginPage()
    {
        var shell = Stack();
        shell.SetBackgroundColor(Paper); shell.SetOnApplyWindowInsetsListener(new Insets());
        var scroll = new ScrollView(this) { VerticalScrollBarEnabled = false, FillViewport = true };
        page = Stack(); page.FocusableInTouchMode = true; Pad(page, 16, 12);
        scroll.AddView(page); shell.AddView(scroll, new LinearLayout.LayoutParams(-1, 0, 1));
        footer = Stack(); shell.AddView(footer);
        SetContentView(shell);
        var brand = Row(page);
        var logo = new ImageView(this);
        logo.SetImageResource(Resource.Drawable.archive_mark);
        brand.AddView(logo, Dp(32), Dp(32)); Space(brand, 8);
        brand.AddView(Text("PKHeX", 21, Ink, true));
        Space(brand, 8); brand.AddView(Text("存档编辑器", 14, Muted)); Space(page, 14);
    }

    Bitmap? Portrait(string key)
    {
        if (images.TryGetValue(key, out var known)) return known;
        portraits ??= new ZipArchive(Assets!.Open("portraits.zip"), ZipArchiveMode.Read);
        foreach (string prefix in new[] { "a", "b" })
        {
            var entry = portraits.GetEntry(prefix + key + ".png");
            if (entry is null) continue;
            using var stream = entry.Open();
            var image = BitmapFactory.DecodeStream(stream);
            if (image is null) continue;
            if (images.Count >= 80) images.Remove(images.Keys.First());
            return images[key] = image;
        }
        return null;
    }
    ImageView Picture(PKM? pk, bool welcome = false)
    {
        var v = new ImageView(this);
        v.SetScaleType(ImageView.ScaleType.FitCenter);
        Bitmap? image = null;
        if (welcome) image = Portrait("_137");
        else if (pk?.Species > 0)
        {
            SpriteName.AllowShinySprite = true;
            string Key(bool shiny) => "_" + SpriteName.GetResourceStringSprite(pk.Species, pk.Form, pk.Gender,
                pk is IFormArgument f ? f.FormArgument : 0, pk.Context, shiny)[1..].Replace('_', '-');
            image = pk.IsEgg ? Portrait("_egg") : Portrait(Key(pk.IsShiny)) ?? Portrait(Key(false)) ?? Portrait("_" + pk.Species);
        }
        if (image is not null) v.SetImageBitmap(image);
        else v.SetImageResource(Resource.Drawable.archive_mark);
        return v;
    }
    void Banner(string title, string details, string? filename, PKM? pk, bool welcome = false)
    {
        var hero = new LinearLayout(this) { Orientation = Orientation.Horizontal };
        hero.SetGravity(GravityFlags.CenterVertical);
        var gradient = new GradientDrawable(GradientDrawable.Orientation.TlBr,
            new int[] { Color.Rgb(135, 19, 35), Color.Rgb(205, 42, 53) });
        gradient.SetCornerRadius(Dp(22)); hero.Background = gradient; Pad(hero, 18, 19);
        page.AddView(hero);
        var info = Stack(); hero.AddView(info, Weight());
        info.AddView(Text(title, 25, Color.White, true)); Space(info, 5);
        info.AddView(Text(details, 14, Color.Rgb(255, 240, 240)));
        if (!string.IsNullOrEmpty(filename)) { Space(info, 5); info.AddView(Text(filename, 12, Color.Rgb(255, 223, 221))); }
        Space(hero, 8);
        var frame = new FrameLayout(this) { Background = Shape(Color.Argb(32, 255, 255, 255), 100, Color.Argb(72, 255, 255, 255)) };
        int size = Dp(welcome ? 92 : 76);
        hero.AddView(frame, size, size);
        var img = Picture(pk, welcome); Pad(img, 5, 5); frame.AddView(img);
    }
    static string Types(PKM pk)
    {
        var pi = pk.PersonalInfo;
        var names = SaveSession.Names.Types;
        string Name(byte id)
        {
            int i = pk.Format <= 2 ? id switch { 7 or 8 or 9 => id - 1, >= 20 and <= 27 => id - 11, _ => id } : id;
            return i < names.Count ? names[i] : "未知";
        }
        return pi.Type1 == pi.Type2 ? Name(pi.Type1) : $"{Name(pi.Type1)} · {Name(pi.Type2)}";
    }
    void SlotCard(LinearLayout parent, Position pos, PKM pk)
    {
        bool compact = !pos.Party;
        var card = new LinearLayout(this) { Orientation = compact ? Orientation.Vertical : Orientation.Horizontal };
        card.SetGravity(compact ? GravityFlags.Center : GravityFlags.CenterVertical);
        bool empty = pk.Species == 0;
        bool selectedSource = moving == pos;
        var color = selectedSource ? Tint : empty ? Paper : Color.White;
        Touch(card, () => Choose(pos), Shape(color, 14, selectedSource ? Accent : Line));
        Pad(card, compact ? 3 : 12, compact ? 6 : 8);
        if (compact) parent.AddView(card, Weight()); else parent.AddView(card);
        string name = empty ? "空位" : MemberName(pk);
        string level = empty ? "" : $"Lv.{pk.CurrentLevel}";
        card.ContentDescription = $"{pos}，{name} {level}";
        if (!empty)
        {
            var icon = Picture(pk);
            if (!compact) icon.Background = Shape(Tint, 14);
            int size = Dp(compact ? 39 : 49); card.AddView(icon, size, size);
        }
        else
        {
            var plus = Text("＋", 23, Muted); plus.Gravity = GravityFlags.Center;
            int size = Dp(compact ? 39 : 49); card.AddView(plus, size, size);
        }
        if (compact)
        {
            var title = Text(empty ? $"空位 {pos.Index + 1}" : name, 12, empty ? Muted : Ink, !empty);
            title.SetSingleLine(true); title.Ellipsize = Android.Text.TextUtils.TruncateAt.End;
            title.Gravity = GravityFlags.Center; card.AddView(title, -1, -2);
            card.AddView(Text(empty ? " " : level, 11, Muted));
        }
        else
        {
            Space(card, 12); var info = Stack(); card.AddView(info, Weight());
            info.AddView(Text(name, 17, Ink, true));
            info.AddView(Text(empty ? "点按导入宝可梦" : Types(pk), 13, Muted));
            Space(card, 6);
            if (!empty)
            {
                var lv = Text(level, 13, Accent, true); lv.Background = Shape(Tint, 8); Pad(lv, 8, 4); card.AddView(lv);
            }
        }
    }
}
