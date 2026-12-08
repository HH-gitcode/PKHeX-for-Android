using System.IO.Compression;
using Android.Animation;
using Android.App;
using Android.Content.Res;
using Android.Graphics;
using Android.Graphics.Drawables;
using Android.Views;
using Android.Views.Animations;
using Android.Widget;
using PKHeX.Core;
using PKHeX.Drawing.PokeSprite;
using PocketEditor;
using Orientation = Android.Widget.Orientation;
using Resource = AndroidApp.Resource;

namespace PocketAndroid;

public sealed partial class MainActivity
{
    bool IsDark => (Resources?.Configuration?.UiMode & UiMode.NightMask) == UiMode.NightYes;

    Color Ink => IsDark ? Color.Rgb(241, 245, 249) : Color.Rgb(15, 23, 42);
    Color Muted => IsDark ? Color.Rgb(148, 163, 184) : Color.Rgb(100, 116, 139);
    Color Accent => IsDark ? Color.Rgb(116, 143, 252) : Color.Rgb(59, 91, 219);
    Color AccentOn => IsDark ? Color.Rgb(13, 17, 23) : Color.White;
    Color Paper => IsDark ? Color.Rgb(13, 17, 23) : Color.Rgb(241, 244, 249);
    Color CardBg => IsDark ? Color.Rgb(22, 29, 41) : Color.White;
    Color SurfaceAlt => IsDark ? Color.Rgb(31, 41, 55) : Color.Rgb(233, 238, 246);
    Color Line => IsDark ? Color.Rgb(40, 52, 70) : Color.Rgb(226, 232, 240);
    Color Tint => IsDark ? Color.Rgb(30, 43, 72) : Color.Rgb(235, 240, 255);
    Color RippleColor => IsDark ? Color.Argb(44, 148, 163, 184) : Color.Argb(24, 59, 91, 219);

    Color OkFg => IsDark ? Color.Rgb(134, 239, 172) : Color.Rgb(22, 101, 52);
    Color OkBg => IsDark ? Color.Rgb(19, 52, 35) : Color.Rgb(220, 252, 231);
    Color BadFg => IsDark ? Color.Rgb(252, 165, 165) : Color.Rgb(185, 28, 28);
    Color BadBg => IsDark ? Color.Rgb(59, 26, 31) : Color.Rgb(254, 226, 226);
    Color WarnFg => IsDark ? Color.Rgb(252, 211, 77) : Color.Rgb(146, 64, 14);
    Color WarnBg => IsDark ? Color.Rgb(58, 43, 18) : Color.Rgb(254, 243, 199);

    Color BoostFg => IsDark ? Color.Rgb(252, 165, 165) : Color.Rgb(220, 38, 38);
    Color HinderFg => IsDark ? Color.Rgb(147, 197, 253) : Color.Rgb(37, 99, 235);

    static readonly Color[] TypePalette =
    [
        Color.Rgb(145, 154, 162), // 0 Normal
        Color.Rgb(214, 65, 97),   // 1 Fighting
        Color.Rgb(124, 162, 224), // 2 Flying
        Color.Rgb(168, 92, 196),  // 3 Poison
        Color.Rgb(219, 114, 56),  // 4 Ground
        Color.Rgb(184, 165, 112), // 5 Rock
        Color.Rgb(131, 184, 34),  // 6 Bug
        Color.Rgb(86, 106, 178),  // 7 Ghost
        Color.Rgb(90, 142, 162),  // 8 Steel
        Color.Rgb(240, 128, 58),  // 9 Fire
        Color.Rgb(54, 146, 220),  // 10 Water
        Color.Rgb(56, 181, 75),   // 11 Grass
        Color.Rgb(224, 176, 16),  // 12 Electric
        Color.Rgb(242, 92, 116),  // 13 Psychic
        Color.Rgb(64, 194, 180),  // 14 Ice
        Color.Rgb(34, 108, 196),  // 15 Dragon
        Color.Rgb(91, 84, 102),   // 16 Dark
        Color.Rgb(230, 118, 212), // 17 Fairy
        Color.Rgb(64, 181, 165),  // 18 Stellar
    ];

    static Color VersionColor(GameVersion v, Color fallback) => v switch
    {
        GameVersion.RD or GameVersion.FR or GameVersion.R or GameVersion.OR or GameVersion.SL => Color.Rgb(220, 53, 69),
        GameVersion.BU or GameVersion.S or GameVersion.AS or GameVersion.X or GameVersion.D or GameVersion.BD => Color.Rgb(37, 99, 235),
        GameVersion.GN or GameVersion.LG or GameVersion.E => Color.Rgb(16, 158, 102),
        GameVersion.YW or GameVersion.GD or GameVersion.HG or GameVersion.GP => Color.Rgb(217, 119, 6),
        GameVersion.C or GameVersion.SW => Color.Rgb(2, 132, 199),
        GameVersion.SI or GameVersion.SS or GameVersion.Pt or GameVersion.W or GameVersion.W2 => Color.Rgb(79, 70, 229),
        GameVersion.B or GameVersion.B2 => Color.Rgb(71, 85, 105),
        GameVersion.P or GameVersion.SP or GameVersion.Y or GameVersion.SH => Color.Rgb(219, 39, 119),
        GameVersion.SN or GameVersion.US => Color.Rgb(234, 88, 12),
        GameVersion.MN or GameVersion.UM or GameVersion.VL => Color.Rgb(124, 58, 237),
        GameVersion.GE => Color.Rgb(180, 115, 60),
        GameVersion.PLA => Color.Rgb(13, 148, 136),
        GameVersion.ZA => Color.Rgb(16, 148, 132),
        _ => fallback,
    };

    LinearLayout footer = null!;
    LinearLayout topActions = null!;
    ZipArchive? portraits;
    readonly Dictionary<string, Bitmap> images = new();

    static Color Blend(Color baseColor, Color tint, float ratio)
    {
        int r = (int)(baseColor.R + (tint.R - baseColor.R) * ratio);
        int g = (int)(baseColor.G + (tint.G - baseColor.G) * ratio);
        int b = (int)(baseColor.B + (tint.B - baseColor.B) * ratio);
        return Color.Rgb(Math.Clamp(r, 0, 255), Math.Clamp(g, 0, 255), Math.Clamp(b, 0, 255));
    }

    static int NormalizeType(PKM pk, byte id)
        => pk.Format <= 2 ? id switch { 7 or 8 or 9 => id - 1, >= 20 and <= 27 => id - 11, _ => id } : id;

    static Color TypeColor(int typeIndex)
        => (uint)typeIndex < TypePalette.Length ? TypePalette[typeIndex] : Color.Rgb(110, 122, 138);

    void SyncSystemBars(Color? statusOverride = null, bool? lightStatusOverride = null)
    {
        if (Window is null) return;
        bool lightStatus = lightStatusOverride ?? !IsDark;
        if (!OperatingSystem.IsAndroidVersionAtLeast(35))
        {
            Window.SetStatusBarColor(statusOverride ?? Paper);
            Window.SetNavigationBarColor(CardBg);
        }
        if (OperatingSystem.IsAndroidVersionAtLeast(30) && Window.InsetsController is { } ctrl)
        {
            int statusMask = (int)WindowInsetsControllerAppearance.LightStatusBars;
            int navMask = (int)WindowInsetsControllerAppearance.LightNavigationBars;
            ctrl.SetSystemBarsAppearance(lightStatus ? statusMask : 0, statusMask);
            ctrl.SetSystemBarsAppearance(IsDark ? 0 : navMask, navMask);
        }
    }

    static Color StageTone(int typeIndex, bool dark)
    {
        // Rich, balanced saturation so pure white typography always has crisp contrast
        Color c = TypeColor(typeIndex);
        // Slightly deepen bright types (Electric, Ice, Rock, Flying, Grass) so white text pops effortlessly
        float lum = (0.299f * c.R + 0.587f * c.G + 0.114f * c.B) / 255f;
        float darken = dark ? 0.36f : (lum > 0.62f ? 0.28f : 0.14f);
        return Blend(c, Color.Rgb(15, 23, 42), darken);
    }

    sealed class StageBackgroundDrawable(Color start, Color end) : Drawable
    {
        readonly Paint bgPaint = new(PaintFlags.AntiAlias);
        readonly Paint glowPaint = new(PaintFlags.AntiAlias);
        readonly Paint markPaint = new(PaintFlags.AntiAlias) { Color = Color.Argb(24, 255, 255, 255) };

        public override void Draw(Canvas canvas)
        {
            var b = Bounds;
            if (b.Width() <= 0 || b.Height() <= 0) return;

            bgPaint.SetShader(new LinearGradient(b.Left, b.Top, b.Right, b.Bottom, start, end, Shader.TileMode.Clamp!));
            canvas.DrawRect(b, bgPaint);

            // Soft radial spotlight behind the floating Pokémon on the right
            float gx = b.Right - b.Width() * 0.24f;
            float gy = b.Bottom - b.Height() * 0.36f;
            float gr = Math.Min(b.Width(), b.Height()) * 0.72f;
            glowPaint.SetShader(new RadialGradient(gx, gy, Math.Max(1f, gr), Color.Argb(56, 255, 255, 255), Color.Transparent, Shader.TileMode.Clamp!));
            canvas.DrawCircle(gx, gy, gr, glowPaint);

            // Large subtle Pokéball arc geometry in lower-right
            int save = canvas.Save();
            float r = Math.Min(b.Width(), b.Height()) * 0.68f;
            float cx = b.Right - r * 0.26f;
            float cy = b.Bottom - r * 0.08f;
            canvas.Rotate(-20f, cx, cy);
            markPaint.SetStyle(Paint.Style.Stroke);
            markPaint.StrokeWidth = r * 0.15f;
            canvas.DrawCircle(cx, cy, r * 0.80f, markPaint);
            canvas.DrawCircle(cx, cy, r * 0.24f, markPaint);
            canvas.DrawLine(cx - r * 0.80f, cy, cx - r * 0.26f, cy, markPaint);
            canvas.DrawLine(cx + r * 0.26f, cy, cx + r * 0.80f, cy, markPaint);
            canvas.RestoreToCount(save);
        }

        public override void SetAlpha(int alpha) { }
        public override void SetColorFilter(ColorFilter? colorFilter) { }
        public override int Opacity => (int)Format.Opaque;
    }

    sealed class ImmersiveInsets(View stageHeader, View bottomShell) : Java.Lang.Object, View.IOnApplyWindowInsetsListener
    {
        public WindowInsets OnApplyWindowInsets(View v, WindowInsets insets)
        {
            if (OperatingSystem.IsAndroidVersionAtLeast(30))
            {
                var p = insets.GetInsets(WindowInsets.Type.SystemBars() | WindowInsets.Type.DisplayCutout() | WindowInsets.Type.Ime());
                stageHeader.SetPadding(stageHeader.PaddingLeft, p.Top, stageHeader.PaddingRight, stageHeader.PaddingBottom);
                bottomShell.SetPadding(p.Left, 0, p.Right, p.Bottom);
            }
            else
            {
                stageHeader.SetPadding(stageHeader.PaddingLeft, insets.SystemWindowInsetTop, stageHeader.PaddingRight, stageHeader.PaddingBottom);
                bottomShell.SetPadding(insets.SystemWindowInsetLeft, 0, insets.SystemWindowInsetRight, insets.SystemWindowInsetBottom);
            }
            return insets;
        }
    }

    Button GlassChip(string caption, Action action)
    {
        var btn = new Button(this) { Text = caption, TextSize = 13 };
        btn.SetAllCaps(false); btn.StateListAnimator = null;
        btn.SetTextColor(Color.White);
        btn.SetTypeface(Typeface.Create("sans-serif-medium", TypefaceStyle.Normal), TypefaceStyle.Normal);
        btn.SetMinimumHeight(Dp(34)); btn.SetMinimumWidth(0); btn.SetMinWidth(0);
        Touch(btn, action, Shape(Color.Argb(46, 255, 255, 255), 18, Color.Argb(68, 255, 255, 255)));
        Pad(btn, 12, 4);
        return btn;
    }

    View FrostedTypePill(int typeIndex, string label)
    {
        var pill = new LinearLayout(this) { Orientation = Orientation.Horizontal };
        pill.SetGravity(GravityFlags.CenterVertical);
        pill.Background = Shape(Color.Argb(52, 255, 255, 255), 100, Color.Argb(80, 255, 255, 255));
        Pad(pill, 9, 4);
        if ((uint)typeIndex < TypeIcons.Length && GetDrawable(TypeIcons[typeIndex]) is { } icon)
        {
            var img = new ImageView(this);
            img.SetImageDrawable(icon);
            int s = Dp(14);
            pill.AddView(img, s, s);
            Space(pill, 5);
        }
        pill.AddView(Text(label, 12, Color.White, true));
        return pill;
    }

    void StyleStageStatusPill(TextView badge, bool? passed, string text)
    {
        badge.Text = text;
        if (passed == true)
        {
            badge.SetTextColor(Color.Rgb(236, 253, 245));
            badge.Background = new RippleDrawable(ColorStateList.ValueOf(Color.Argb(48, 255, 255, 255)),
                Shape(Color.Argb(205, 22, 163, 74), 100, Color.Argb(90, 255, 255, 255)), null);
        }
        else if (passed == false)
        {
            badge.SetTextColor(Color.White);
            badge.Background = new RippleDrawable(ColorStateList.ValueOf(Color.Argb(48, 255, 255, 255)),
                Shape(Color.Argb(220, 220, 38, 38), 100, Color.Argb(90, 255, 255, 255)), null);
        }
        else
        {
            badge.SetTextColor(Color.White);
            badge.Background = new RippleDrawable(ColorStateList.ValueOf(Color.Argb(48, 255, 255, 255)),
                Shape(Color.Argb(56, 255, 255, 255), 100, Color.Argb(80, 255, 255, 255)), null);
        }
    }

    sealed class PassportBackgroundDrawable(Color versionAccent) : Drawable
    {
        readonly Paint bgPaint = new(PaintFlags.AntiAlias);
        readonly Paint glowPaint = new(PaintFlags.AntiAlias);
        readonly Paint linePaint = new(PaintFlags.AntiAlias) { Color = Color.Argb(18, 255, 255, 255), StrokeWidth = 2f };
        readonly Paint stripePaint = new(PaintFlags.AntiAlias) { Color = Color.Argb(28, versionAccent.R, versionAccent.G, versionAccent.B) };

        public override void Draw(Canvas canvas)
        {
            var b = Bounds;
            if (b.Width() <= 0 || b.Height() <= 0) return;

            // Deep obsidian-indigo League Passport base with subtle version tint
            Color deepStart = Blend(Color.Rgb(15, 22, 38), versionAccent, 0.22f);
            Color deepEnd = Blend(Color.Rgb(24, 34, 56), versionAccent, 0.30f);
            bgPaint.SetShader(new LinearGradient(b.Left, b.Top, b.Right, b.Bottom, deepStart, deepEnd, Shader.TileMode.Clamp!));
            canvas.DrawRect(b, bgPaint);

            // Architectural diagonal ribbon band (distinct from Pokémon stage's circular Pokéball!)
            int save = canvas.Save();
            using var band = new Android.Graphics.Path();
            band.MoveTo(b.Right - b.Width() * 0.48f, b.Top);
            band.LineTo(b.Right - b.Width() * 0.22f, b.Top);
            band.LineTo(b.Right - b.Width() * 0.44f, b.Bottom);
            band.LineTo(b.Right - b.Width() * 0.70f, b.Bottom);
            band.Close();
            canvas.DrawPath(band, stripePaint);

            // Crisp architectural diagonal micro-lines
            linePaint.SetStyle(Paint.Style.Stroke);
            for (int i = -1; i <= 5; i++)
            {
                float x = b.Right - i * (b.Width() * 0.14f);
                canvas.DrawLine(x, b.Top, x - b.Height() * 0.55f, b.Bottom, linePaint);
            }

            // Soft spotlight behind the standing Trainer on the right
            float gx = b.Right - b.Width() * 0.20f;
            float gy = b.Bottom - b.Height() * 0.42f;
            float gr = Math.Min(b.Width(), b.Height()) * 0.68f;
            glowPaint.SetShader(new RadialGradient(gx, gy, Math.Max(1f, gr), Color.Argb(54, versionAccent.R, versionAccent.G, versionAccent.B), Color.Transparent, Shader.TileMode.Clamp!));
            canvas.DrawCircle(gx, gy, gr, glowPaint);
            canvas.RestoreToCount(save);
        }

        public override void SetAlpha(int alpha) { }
        public override void SetColorFilter(ColorFilter? colorFilter) { }
        public override int Opacity => (int)Format.Opaque;
    }

    Color BeginTrainerPassportPage(
        SaveSession s,
        (string Caption, Action Run)[] navActions,
        Action onOpenSave,
        Action onSwitchGame,
        Action onTrainerInfo)
    {
        bool isBlank = s.FileName.Length == 0;
        bool isFemale = s.Save.Gender == 1;
        Color versionColor = VersionColor(s.Save.Version, Accent);
        Color headerTop = Blend(Color.Rgb(15, 22, 38), versionColor, 0.22f);
        Color uiAccent = IsDark ? Blend(versionColor, Color.White, 0.25f) : versionColor;

        var shell = Stack();
        shell.SetBackgroundColor(Paper);

        var scroll = new ScrollView(this) { VerticalScrollBarEnabled = false, FillViewport = true };
        var content = Stack();
        content.SetBackgroundColor(Paper);
        content.FocusableInTouchMode = true;
        content.DescendantFocusability = DescendantFocusability.BeforeDescendants;
        scroll.AddView(content);
        shell.AddView(scroll, new LinearLayout.LayoutParams(-1, 0, 1));
        footer = Stack();
        shell.AddView(footer);

        // Full-bleed dark League Passport header
        var stageOuter = new FrameLayout(this) { Background = new PassportBackgroundDrawable(versionColor) };
        content.AddView(stageOuter);

        var stageInner = Stack();
        stageOuter.AddView(stageInner, new FrameLayout.LayoutParams(-1, -2));

        // Large subtle generation stamp watermark in upper-right
        var genStamp = Tnum(Text($"GEN {s.Save.Generation}", 36, Color.Argb(24, 255, 255, 255), true));
        var stampLp = new FrameLayout.LayoutParams(-2, -2, GravityFlags.Bottom | GravityFlags.End);
        stampLp.BottomMargin = Dp(92); stampLp.RightMargin = Dp(14);
        stageOuter.AddView(genStamp, stampLp);

        // Top floating glass bar: Pokéball logo + PKHeX wordmark left, glass nav chips right
        var topBar = new LinearLayout(this) { Orientation = Orientation.Horizontal };
        topBar.SetGravity(GravityFlags.CenterVertical);
        Pad(topBar, 14, 10);
        var logo = new ImageView(this);
        logo.SetImageResource(Resource.Drawable.archive_mark);
        topBar.AddView(logo, Dp(26), Dp(26)); Space(topBar, 7);
        topBar.AddView(Text("PKHeX", 17, Color.White, true));
        topBar.AddView(new Space(this), Weight());
        for (int i = 0; i < navActions.Length; i++)
        {
            if (i > 0) Space(topBar, 5);
            topBar.AddView(GlassChip(navActions[i].Caption, navActions[i].Run));
        }
        stageInner.AddView(topBar);

        // Main Passport Hero row: Game & Trainer identity left + Frameless standing Trainer right
        var heroRow = new LinearLayout(this) { Orientation = Orientation.Horizontal };
        heroRow.SetGravity(GravityFlags.CenterVertical);
        Pad(heroRow, 18, 4);
        if (isBlank) Touch(heroRow, onOpenSave, Shape(Color.Transparent, 14));
        else Touch(heroRow, onTrainerInfo, Shape(Color.Transparent, 14));

        var info = Stack();
        // Version accent badge line
        var badgeRow = Row(info);
        var dot = new View(this) { Background = Shape(Blend(versionColor, Color.White, 0.25f), 100) };
        badgeRow.AddView(dot, Dp(8), Dp(8)); Space(badgeRow, 6);
        string tagLine = isBlank
            ? $"空白工作区　·　第 {s.Save.Generation} 世代"
            : $"训练家护照　·　ID {s.Save.DisplayTID}";
        badgeRow.AddView(Tnum(Text(tagLine, 12, Color.Argb(215, 255, 255, 255), true)));
        Space(info, 4);

        var titleView = Text((isBlank ? "空白存档 · " : "宝可梦 · ") + s.VersionName, 24, Color.White, true);
        titleView.SetSingleLine(true); titleView.Ellipsize = Android.Text.TextUtils.TruncateAt.End;
        info.AddView(titleView);
        Space(info, 6);

        if (isBlank)
        {
            info.AddView(Text($"训练家 {s.Save.OT} · 点按导入存档", 12, Color.Argb(185, 255, 255, 255)));
        }
        else
        {
            var trainerRow = Row(info);
            Color gColor = isFemale ? Color.Rgb(244, 114, 150) : Color.Rgb(96, 165, 250);
            var gPill = Text(isFemale ? $"♀ {s.Save.OT}" : $"♂ {s.Save.OT}", 12, Color.White, true);
            gPill.Background = Shape(Color.Argb(62, gColor.R, gColor.G, gColor.B), 100, Color.Argb(130, gColor.R, gColor.G, gColor.B));
            Pad(gPill, 10, 4);
            trainerRow.AddView(gPill);
            if (!string.IsNullOrEmpty(s.FileName))
            {
                Space(trainerRow, 7);
                var fTxt = Text(s.FileName, 11, Color.Argb(180, 255, 255, 255));
                fTxt.SetSingleLine(true); fTxt.Ellipsize = Android.Text.TextUtils.TruncateAt.End;
                trainerRow.AddView(fTxt, Weight());
            }
        }
        heroRow.AddView(info, Weight());

        // Frameless full-body standing Trainer (or floating Pokéball emblem for blank workspace)
        Space(heroRow, 6);
        var figureStage = new FrameLayout(this);
        var plinth = new View(this);
        var plinthBg = new GradientDrawable();
        plinthBg.SetShape(ShapeType.Oval);
        plinthBg.SetColor(Color.Argb(68, 0, 0, 0));
        plinth.Background = plinthBg;
        var plinthLp = new FrameLayout.LayoutParams(Dp(68), Dp(12), GravityFlags.Bottom | GravityFlags.CenterHorizontal);
        plinthLp.BottomMargin = Dp(2);
        figureStage.AddView(plinth, plinthLp);

        var figImg = new ImageView(this);
        figImg.SetScaleType(ImageView.ScaleType.FitCenter);
        if (isBlank)
        {
            figImg.SetImageResource(Resource.Drawable.archive_mark);
            var flp = new FrameLayout.LayoutParams(Dp(68), Dp(68), GravityFlags.Center);
            figureStage.AddView(figImg, flp);
        }
        else if (TrainerPortrait(s.Save) is { } sprite)
        {
            figImg.SetImageBitmap(sprite);
            var flp = new FrameLayout.LayoutParams(Dp(104), Dp(104), GravityFlags.CenterHorizontal | GravityFlags.Bottom);
            flp.BottomMargin = Dp(4);
            figureStage.AddView(figImg, flp);
        }
        heroRow.AddView(figureStage, Dp(106), Dp(108));
        stageInner.AddView(heroRow);

        // Bottom Passport Strip: 3-column metrics bar for real save, or quick Import / Switch Game pills for blank save
        Space(stageInner, 8);
        if (isBlank)
        {
            var ctaRow = new LinearLayout(this) { Orientation = Orientation.Horizontal };
            Pad(ctaRow, 16, 0);
            var openBtn = ButtonFor("导入本地存档　›", onOpenSave, true);
            openBtn.Background = new RippleDrawable(ColorStateList.ValueOf(Color.Argb(48, 255, 255, 255)), Shape(versionColor, 13), null);
            openBtn.SetTextColor(Color.White);
            openBtn.SetMinimumHeight(Dp(40));
            ctaRow.AddView(openBtn, Weight(1.2f));
            Space(ctaRow, 8);
            var swBtn = GlassChip($"切换游戏 · {s.VersionName}", onSwitchGame);
            swBtn.SetMinimumHeight(Dp(40));
            ctaRow.AddView(swBtn, Weight());
            stageInner.AddView(ctaRow);
        }
        else
        {
            int boxEntities = 0;
            if (s.Save.HasBox)
                for (int b = 0; b < s.Save.BoxCount; b++)
                    for (int i = 0; i < s.Save.BoxSlotCount; i++)
                        if (s.Save.GetBoxSlotAtIndex(b, i).Species != 0) boxEntities++;

            var barWrap = new LinearLayout(this) { Orientation = Orientation.Horizontal };
            barWrap.SetGravity(GravityFlags.CenterVertical);
            var barLp = new LinearLayout.LayoutParams(-1, -2);
            barLp.LeftMargin = Dp(16); barLp.RightMargin = Dp(16);
            Touch(barWrap, onTrainerInfo, Shape(Color.Argb(34, 255, 255, 255), 14, Color.Argb(48, 255, 255, 255)));
            Pad(barWrap, 8, 9);

            void Metric(string label, string val, bool divider)
            {
                if (divider)
                {
                    var div = new View(this);
                    div.SetBackgroundColor(Color.Argb(44, 255, 255, 255));
                    barWrap.AddView(div, 1, Dp(24));
                }
                var col = new LinearLayout(this) { Orientation = Orientation.Vertical };
                col.SetGravity(GravityFlags.CenterHorizontal);
                col.AddView(Tnum(Text(val, 14, Color.White, true)));
                col.AddView(Text(label, 10, Color.Argb(175, 255, 255, 255)));
                barWrap.AddView(col, Weight());
            }

            bool first = true;
            if (s.Save.HasParty) { Metric("队伍", $"{s.Save.PartyCount} / 6", !first); first = false; }
            if (s.Save.HasBox) { Metric("盒子精灵", $"{boxEntities} 只", !first); first = false; }
            if (s.Save.State.Exportable) { Metric("持有金钱", $"₽ {s.Save.Money:N0}", !first); }
            stageInner.AddView(barWrap, barLp);
        }
        Space(stageInner, 30);

        // Full-width rising sheet overlapping bottom of dark Passport header
        page = Stack();
        page.Background = SheetShape(Paper, 26);
        var sheetLp = new LinearLayout.LayoutParams(-1, -2);
        sheetLp.TopMargin = -Dp(20);
        content.AddView(page, sheetLp);

        shell.SetOnApplyWindowInsetsListener(new ImmersiveInsets(stageInner, shell));
        SetContentView(shell);
        content.RequestFocus();
        scroll.Post(() => scroll.ScrollTo(0, 0));
        SyncSystemBars(headerTop, lightStatusOverride: false);
        return uiAccent;
    }

    (TextView Title, TextView Details, TextView StatusBadge, Color StageAccent) BeginPokemonStagePage(
        PKM pk,
        string contextMeta,
        (string Caption, Action Run)[] navActions,
        Action onStatusClick,
        Action onSpriteClick)
    {
        var pi = pk.PersonalInfo;
        int t1 = NormalizeType(pk, pi.Type1);
        int t2 = NormalizeType(pk, pi.Type2);
        Color start = StageTone(t1, IsDark);
        Color end = t2 != t1 ? StageTone(t2, IsDark) : Blend(start, Color.White, IsDark ? 0.08f : 0.16f);
        Color accent = IsDark ? Blend(TypeColor(t1), Color.White, 0.25f) : StageTone(t1, false);

        var shell = Stack();
        shell.SetBackgroundColor(CardBg);

        // Full-bleed colored header + rising sheet inside a ScrollView
        var scroll = new ScrollView(this) { VerticalScrollBarEnabled = false, FillViewport = true };
        var content = Stack();
        content.SetBackgroundColor(CardBg);
        content.FocusableInTouchMode = true;
        content.DescendantFocusability = DescendantFocusability.BeforeDescendants;
        scroll.AddView(content);
        shell.AddView(scroll, new LinearLayout.LayoutParams(-1, 0, 1));
        footer = Stack();
        shell.AddView(footer);

        // Stage container (extends cleanly behind status bar and behind the sheet's top 26dp rounded corners)
        var stageOuter = new FrameLayout(this) { Background = new StageBackgroundDrawable(start, end) };
        content.AddView(stageOuter);

        var stageInner = Stack();
        stageOuter.AddView(stageInner, new FrameLayout.LayoutParams(-1, -2));

        // Giant translucent Pokédex number watermark tucked cleanly behind the sprite
        var dexMark = Tnum(Text($"#{pk.Species:D4}", 44, Color.Argb(28, 255, 255, 255), true));
        var dexLp = new FrameLayout.LayoutParams(-2, -2, GravityFlags.Bottom | GravityFlags.End);
        dexLp.BottomMargin = Dp(88); dexLp.RightMargin = Dp(14);
        stageOuter.AddView(dexMark, dexLp);

        // Top floating glass bar (nav actions left, compact legality pill right)
        var topBar = new LinearLayout(this) { Orientation = Orientation.Horizontal };
        topBar.SetGravity(GravityFlags.CenterVertical);
        Pad(topBar, 14, 10);
        for (int i = 0; i < navActions.Length; i++)
        {
            if (i > 0) Space(topBar, 6);
            topBar.AddView(GlassChip(navActions[i].Caption, navActions[i].Run));
        }
        topBar.AddView(new Space(this), Weight());
        var statusBadge = Text("检查中…", 12, Color.White, true);
        statusBadge.SetSingleLine(true);
        Pad(statusBadge, 11, 5);
        Touch(statusBadge, onStatusClick, Shape(Color.Argb(56, 255, 255, 255), 100));
        topBar.AddView(statusBadge);
        stageInner.AddView(topBar);

        // Main hero row: crisp white editorial info left + free-floating Pokémon right (NO circle box!)
        var heroRow = new LinearLayout(this) { Orientation = Orientation.Horizontal };
        heroRow.SetGravity(GravityFlags.CenterVertical);
        Pad(heroRow, 18, 4);

        var info = Stack();
        var metaText = Tnum(Text(contextMeta, 12, Color.Argb(220, 255, 255, 255), true));
        metaText.SetSingleLine(true); metaText.Ellipsize = Android.Text.TextUtils.TruncateAt.End;
        info.AddView(metaText);
        Space(info, 3);
        var titleText = Text(MemberName(pk), 26, Color.White, true);
        titleText.SetSingleLine(true); titleText.Ellipsize = Android.Text.TextUtils.TruncateAt.End;
        info.AddView(titleText);
        Space(info, 9);
        var typeRow = Row(info);
        var names = SaveSession.Names.Types;
        string TName(int i) => (uint)i < names.Count ? names[i] : "未知";
        typeRow.AddView(FrostedTypePill(t1, TName(t1)));
        if (t2 != t1) { Space(typeRow, 6); typeRow.AddView(FrostedTypePill(t2, TName(t2))); }
        heroRow.AddView(info, Weight());

        // Free-floating Pokémon with soft elliptical ground shadow
        Space(heroRow, 6);
        var spriteStage = new FrameLayout(this);
        var shadow = new View(this);
        var shadowBg = new GradientDrawable();
        shadowBg.SetShape(ShapeType.Oval);
        shadowBg.SetColor(Color.Argb(54, 0, 0, 0));
        shadow.Background = shadowBg;
        var shadowLp = new FrameLayout.LayoutParams(Dp(78), Dp(14), GravityFlags.Bottom | GravityFlags.CenterHorizontal);
        shadowLp.BottomMargin = Dp(4);
        spriteStage.AddView(shadow, shadowLp);

        var spriteImg = Picture(pk);
        var imgLp = new FrameLayout.LayoutParams(Dp(108), Dp(90), GravityFlags.CenterHorizontal | GravityFlags.Top);
        spriteStage.AddView(spriteImg, imgLp);
        Touch(spriteStage, onSpriteClick, Shape(Color.Transparent, 16));
        heroRow.AddView(spriteStage, Dp(114), Dp(98));
        stageInner.AddView(heroRow);
        Space(stageInner, 28); // space for rising sheet overlap

        // Full-width rising sheet overlapping bottom of stage
        page = Stack();
        page.Background = SheetShape(CardBg, 26);
        var sheetLp = new LinearLayout.LayoutParams(-1, -2);
        sheetLp.TopMargin = -Dp(20);
        content.AddView(page, sheetLp);

        shell.SetOnApplyWindowInsetsListener(new ImmersiveInsets(stageInner, shell));
        SetContentView(shell);
        content.RequestFocus();
        scroll.Post(() => scroll.ScrollTo(0, 0));
        SyncSystemBars(start, lightStatusOverride: false);
        return (titleText, metaText, statusBadge, accent);
    }

    GradientDrawable Shape(Color fill, int radius, Color? border = null, int strokeDp = 1)
    {
        var bg = new GradientDrawable();
        bg.SetColor(fill);
        bg.SetCornerRadius(Dp(radius));
        if (border.HasValue) bg.SetStroke(Dp(strokeDp), border.Value);
        return bg;
    }

    // Borderless elevated card on light mode; subtle hairline border on dark mode
    GradientDrawable CardSurface(int radius = 18)
        => Shape(CardBg, radius, IsDark ? Line : null);

    GradientDrawable DashedShape(Color fill, int radius, Color border)
    {
        var bg = new GradientDrawable();
        bg.SetColor(fill);
        bg.SetCornerRadius(Dp(radius));
        bg.SetStroke(Dp(1), border, Dp(5), Dp(4));
        return bg;
    }

    GradientDrawable SheetShape(Color fill, int topRadius)
    {
        float r = Dp(topRadius);
        var bg = new GradientDrawable();
        bg.SetColor(fill);
        bg.SetCornerRadii([r, r, r, r, 0, 0, 0, 0]);
        return bg;
    }

    // Hero background with soft theme gradient + subtle rotated Pokéball watermark
    Drawable HeroSurface(Color accent)
    {
        var start = Blend(CardBg, accent, IsDark ? 0.24f : 0.11f);
        var end = CardBg;
        var border = IsDark ? Blend(Line, accent, 0.35f) : Blend(Line, accent, 0.18f);
        var watermark = Color.Argb(IsDark ? 20 : 14, accent.R, accent.G, accent.B);
        return new PokeballWatermarkDrawable(start, end, border, watermark, Dp(20), Dp(1));
    }

    sealed class PokeballWatermarkDrawable(Color start, Color end, Color border, Color markColor, float radius, float stroke) : Drawable
    {
        readonly RectF rect = new();
        readonly Paint fillPaint = new(PaintFlags.AntiAlias);
        readonly Paint borderPaint = new(PaintFlags.AntiAlias) { StrokeWidth = stroke, Color = border };
        readonly Paint markPaint = new(PaintFlags.AntiAlias) { Color = markColor };

        public override void Draw(Canvas canvas)
        {
            var b = Bounds;
            if (b.Width() <= 0 || b.Height() <= 0) return;
            rect.Set(b.Left + stroke / 2f, b.Top + stroke / 2f, b.Right - stroke / 2f, b.Bottom - stroke / 2f);

            fillPaint.SetShader(new LinearGradient(rect.Left, rect.Top, rect.Right, rect.Bottom, start, end, Shader.TileMode.Clamp!));
            canvas.DrawRoundRect(rect, radius, radius, fillPaint);

            // Clipped rotated Pokéball watermark in lower-right
            int save = canvas.Save();
            using var clip = new Android.Graphics.Path();
            clip.AddRoundRect(rect, radius, radius, Android.Graphics.Path.Direction.Cw!);
            canvas.ClipPath(clip);

            float r = Math.Min(rect.Width(), rect.Height()) * 0.62f;
            float cx = rect.Right - r * 0.42f;
            float cy = rect.Bottom - r * 0.18f;
            canvas.Rotate(-22f, cx, cy);

            markPaint.SetStyle(Paint.Style.Stroke);
            markPaint.StrokeWidth = r * 0.16f;
            canvas.DrawCircle(cx, cy, r * 0.82f, markPaint);
            canvas.DrawCircle(cx, cy, r * 0.24f, markPaint);
            canvas.DrawLine(cx - r * 0.82f, cy, cx - r * 0.26f, cy, markPaint);
            canvas.DrawLine(cx + r * 0.26f, cy, cx + r * 0.82f, cy, markPaint);
            canvas.RestoreToCount(save);

            borderPaint.SetStyle(Paint.Style.Stroke);
            canvas.DrawRoundRect(rect, radius, radius, borderPaint);
        }

        public override void SetAlpha(int alpha) { }
        public override void SetColorFilter(ColorFilter? colorFilter) { }
        public override int Opacity => (int)Format.Translucent;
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
    static TextView Tnum(TextView v) { v.FontFeatureSettings = "tnum"; return v; }
    static LinearLayout.LayoutParams Weight(float w = 1) => new(0, -2, w);

    void Elevate(View v, int dp = 2)
    {
        if (!IsDark) v.Elevation = Dp(dp);
    }

    static void Haptic(View v) => v.PerformHapticFeedback(FeedbackConstants.ClockTick);

    void AnimateIn(View v)
    {
        v.Alpha = 0f;
        v.TranslationY = Dp(6);
        v.Animate()!.Alpha(1f)!.TranslationY(0f)!.SetDuration(160)!.SetInterpolator(new DecelerateInterpolator())!.Start();
    }

    static void AnimateBarWidth(View bar, int targetPx, int heightPx)
    {
        int start = bar.LayoutParameters?.Width ?? 0;
        if (start < 0) start = 0;
        if (start == targetPx)
        {
            bar.LayoutParameters = new FrameLayout.LayoutParams(targetPx, heightPx);
            return;
        }
        var anim = ValueAnimator.OfInt(start, targetPx)!;
        anim.SetDuration(220);
        anim.SetInterpolator(new DecelerateInterpolator());
        anim.Update += (_, e) =>
        {
            int w = (int)e.Animation!.AnimatedValue!;
            bar.LayoutParameters = new FrameLayout.LayoutParams(w, heightPx);
        };
        anim.Start();
    }

    ImageView Chevron()
    {
        var iv = new ImageView(this);
        iv.SetImageResource(Resource.Drawable.ic_chevron_right);
        iv.SetColorFilter(Muted);
        iv.LayoutParameters = new LinearLayout.LayoutParams(Dp(18), Dp(18));
        return iv;
    }

    void Touch(View v, Action action, Drawable background)
    {
        v.Background = new RippleDrawable(ColorStateList.ValueOf(RippleColor), background, null);
        v.Focusable = true;
        v.Click += (_, _) => Guard(action);
    }

    Button ButtonFor(string caption, Action action, bool primary = false)
    {
        var btn = new Button(this) { Text = caption, TextSize = 14 };
        btn.SetAllCaps(false); btn.StateListAnimator = null;
        btn.SetTextColor(primary ? AccentOn : Ink);
        btn.SetTypeface(Typeface.Create("sans-serif-medium", TypefaceStyle.Normal), TypefaceStyle.Normal);
        btn.SetMinimumHeight(Dp(46)); btn.SetMinimumWidth(0); btn.SetMinWidth(0);
        Touch(btn, action, Shape(primary ? Accent : CardBg, 13, primary ? null : (IsDark ? Line : null)));
        if (!primary) Elevate(btn, 1);
        Pad(btn, 12, 6);
        return btn;
    }

    // Borderless ghost chip for top bar & compact inline actions
    Button TopChip(string caption, Action action, bool primary = false)
    {
        var btn = new Button(this) { Text = caption, TextSize = 13 };
        btn.SetAllCaps(false); btn.StateListAnimator = null;
        btn.SetTextColor(primary ? AccentOn : Ink);
        btn.SetTypeface(Typeface.Create("sans-serif-medium", TypefaceStyle.Normal), TypefaceStyle.Normal);
        btn.SetMinimumHeight(Dp(34)); btn.SetMinimumWidth(0); btn.SetMinWidth(0);
        Color ghost = Blend(Paper, Ink, IsDark ? 0.08f : 0.05f);
        Touch(btn, action, Shape(primary ? Accent : ghost, 18));
        Pad(btn, 11, 4);
        return btn;
    }

    View TypePill(int typeIndex, string label, bool small = false)
    {
        var pill = new LinearLayout(this) { Orientation = Orientation.Horizontal };
        pill.SetGravity(GravityFlags.CenterVertical);
        pill.Background = Shape(TypeColor(typeIndex), 100);
        Pad(pill, small ? 6 : 8, small ? 2 : 3);
        if ((uint)typeIndex < TypeIcons.Length && GetDrawable(TypeIcons[typeIndex]) is { } icon)
        {
            var img = new ImageView(this);
            img.SetImageDrawable(icon);
            int s = Dp(small ? 12 : 14);
            pill.AddView(img, s, s);
            Space(pill, 4);
        }
        var txt = Text(label, small ? 10 : 12, Color.White, true);
        pill.AddView(txt);
        return pill;
    }

    void AddTypePills(LinearLayout container, PKM pk, bool small = false)
    {
        container.RemoveAllViews();
        var pi = pk.PersonalInfo;
        var names = SaveSession.Names.Types;
        int t1 = NormalizeType(pk, pi.Type1);
        int t2 = NormalizeType(pk, pi.Type2);
        string Name(int i) => (uint)i < names.Count ? names[i] : "未知";
        container.AddView(TypePill(t1, Name(t1), small));
        if (t2 != t1)
        {
            Space(container, small ? 4 : 6);
            container.AddView(TypePill(t2, Name(t2), small));
        }
    }

    Bitmap? BallBitmap(int ballId)
    {
        if (ballId <= 0) return null;
        string key = "ball_" + ballId;
        if (images.TryGetValue(key, out var cached)) return cached;
        try
        {
            using var stream = Assets!.Open($"balls/_ball{ballId}.png");
            using var raw = BitmapFactory.DecodeStream(stream);
            if (raw is null) return null;
            var crisp = Bitmap.CreateScaledBitmap(raw, raw.Width * 3, raw.Height * 3, false);
            return images[key] = crisp;
        }
        catch (Exception) { return null; }
    }

    void BallIcon(TextView view, int ballId)
    {
        var bmp = BallBitmap(ballId);
        Drawable? d = bmp != null ? new BitmapDrawable(Resources, bmp) : null;
        d?.SetBounds(0, 0, Dp(20), Dp(20));
        view.SetCompoundDrawables(d, null, null, null);
        view.CompoundDrawablePadding = Dp(7);
    }

    Bitmap? OverlayBitmap(string key, int resId)
    {
        if (images.TryGetValue(key, out var cached)) return cached;
        using var raw = BitmapFactory.DecodeResource(Resources, resId);
        if (raw is null) return null;
        var crisp = Bitmap.CreateScaledBitmap(raw, raw.Width * 3, raw.Height * 3, false);
        return images[key] = crisp;
    }

    void BeginPage(params (string Caption, Action Run, bool Primary)[] barActions)
    {
        var shell = Stack();
        shell.SetBackgroundColor(Paper);
        shell.SetOnApplyWindowInsetsListener(new Insets());

        // Calm borderless top app bar
        var bar = new LinearLayout(this) { Orientation = Orientation.Horizontal };
        bar.SetGravity(GravityFlags.CenterVertical);
        bar.SetBackgroundColor(Paper);
        Pad(bar, 14, 8);
        var logo = new ImageView(this);
        logo.SetImageResource(Resource.Drawable.archive_mark);
        bar.AddView(logo, Dp(28), Dp(28)); Space(bar, 8);
        var brand = Text("PKHeX", 18, Ink, true);
        bar.AddView(brand);
        topActions = new LinearLayout(this) { Orientation = Orientation.Horizontal };
        topActions.SetGravity(GravityFlags.End | GravityFlags.CenterVertical);
        bar.AddView(topActions, Weight());
        for (int i = 0; i < barActions.Length; i++)
        {
            if (i > 0) Space(topActions, 5);
            var a = barActions[i];
            topActions.AddView(TopChip(a.Caption, a.Run, a.Primary));
        }
        shell.AddView(bar);

        var scroll = new ScrollView(this) { VerticalScrollBarEnabled = false, FillViewport = true };
        page = Stack(); page.FocusableInTouchMode = true; Pad(page, 14, 4);
        scroll.AddView(page);
        shell.AddView(scroll, new LinearLayout.LayoutParams(-1, 0, 1));
        footer = Stack();
        shell.AddView(footer);
        SetContentView(shell);
        SyncSystemBars();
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
            if (images.Count >= 96) images.Remove(images.Keys.First());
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

    (TextView Title, TextView Details, LinearLayout TypeRow, TextView? StatusBadge) HeroBanner(
        string title, string details, string? subtitle, PKM? pk, Action? onStatusClick = null)
    {
        Color tint = pk is { Species: > 0 } ? TypeColor(NormalizeType(pk, pk.PersonalInfo.Type1)) : Accent;
        var hero = new LinearLayout(this) { Orientation = Orientation.Horizontal };
        hero.SetGravity(GravityFlags.CenterVertical);
        hero.Background = HeroSurface(tint);
        Elevate(hero, 3);
        Pad(hero, 16, 14);
        page.AddView(hero);

        var info = Stack(); hero.AddView(info, Weight());
        var titleView = Text(title, 21, Ink, true);
        titleView.SetSingleLine(true); titleView.Ellipsize = Android.Text.TextUtils.TruncateAt.End;
        info.AddView(titleView); Space(info, 3);
        var detailsView = Tnum(Text(details, 13, Muted));
        info.AddView(detailsView);

        var typeRow = new LinearLayout(this) { Orientation = Orientation.Horizontal };
        typeRow.SetGravity(GravityFlags.CenterVertical);
        if (pk is { Species: > 0 })
        {
            Space(info, 7);
            info.AddView(typeRow);
            AddTypePills(typeRow, pk);
        }
        else if (!string.IsNullOrEmpty(subtitle))
        {
            Space(info, 4);
            info.AddView(Text(subtitle, 12, Muted));
        }

        TextView? badge = null;
        if (onStatusClick != null)
        {
            Space(info, 8);
            badge = Text("正在检查合法性…", 12, WarnFg, true);
            badge.SetSingleLine(true);
            Pad(badge, 10, 5);
            Touch(badge, onStatusClick, Shape(WarnBg, 100));
            info.AddView(badge, new LinearLayout.LayoutParams(-2, -2));
        }

        Space(hero, 10);
        var frame = new FrameLayout(this) { Background = Shape(Blend(CardBg, tint, IsDark ? 0.22f : 0.10f), 100, Blend(Line, tint, 0.30f)) };
        int size = Dp(74);
        hero.AddView(frame, size, size);
        var img = Picture(pk); Pad(img, 5, 5); frame.AddView(img);
        return (titleView, detailsView, typeRow, badge);
    }

    static string TrainerKey(SaveFile sav)
    {
        bool f = sav.Gender == 1;
        return sav.Version switch
        {
            GameVersion.RD or GameVersion.GN or GameVersion.BU or GameVersion.YW or GameVersion.RB or GameVersion.RBY => "red",
            GameVersion.GD or GameVersion.SI or GameVersion.GS => "ethan",
            GameVersion.C => f ? "kris" : "ethan",
            GameVersion.FR or GameVersion.LG or GameVersion.FRLG => f ? "leaf" : "red",
            GameVersion.R or GameVersion.S or GameVersion.E or GameVersion.RS or GameVersion.RSE or GameVersion.OR or GameVersion.AS or GameVersion.ORAS => f ? "may" : "brendan",
            GameVersion.D or GameVersion.P or GameVersion.Pt or GameVersion.DP or GameVersion.DPPt or GameVersion.BD or GameVersion.SP or GameVersion.BDSP => f ? "dawn" : "lucas",
            GameVersion.HG or GameVersion.SS or GameVersion.HGSS => f ? "lyra" : "ethan",
            GameVersion.B or GameVersion.W or GameVersion.BW => f ? "hilda" : "hilbert",
            GameVersion.B2 or GameVersion.W2 or GameVersion.B2W2 => f ? "rosa" : "nate",
            GameVersion.X or GameVersion.Y or GameVersion.XY => f ? "serena" : "calem",
            GameVersion.SN or GameVersion.MN or GameVersion.US or GameVersion.UM or GameVersion.SM or GameVersion.USUM => f ? "selene" : "elio",
            GameVersion.GP or GameVersion.GE or GameVersion.GG => f ? "elaine" : "chase",
            GameVersion.SW or GameVersion.SH or GameVersion.SWSH => f ? "gloria" : "victor",
            GameVersion.PLA => f ? "akari" : "rei",
            GameVersion.SL or GameVersion.VL or GameVersion.SV => f ? "juliana" : "florian",
            GameVersion.ZA => f ? "harmony" : "paxton",
            _ => f ? "hilda" : "red",
        };
    }

    Bitmap? TrainerPortrait(SaveFile sav)
    {
        string key = "tr_" + TrainerKey(sav);
        if (images.TryGetValue(key, out var cached)) return cached;
        try
        {
            using var stream = Assets!.Open($"trainers/{TrainerKey(sav)}.png");
            using var raw = BitmapFactory.DecodeStream(stream);
            if (raw is null) return null;
            var crisp = Bitmap.CreateScaledBitmap(raw, raw.Width * 3, raw.Height * 3, false);
            return images[key] = crisp;
        }
        catch (Exception) { return null; }
    }

    void SaveBanner(SaveSession s, Action? onClick = null)
    {
        bool isBlank = s.FileName.Length == 0;
        bool isFemale = s.Save.Gender == 1;
        Color tint = VersionColor(s.Save.Version, Accent);

        var card = Stack();
        var bg = HeroSurface(tint);
        if (onClick != null) Touch(card, onClick, bg);
        else card.Background = bg;
        Elevate(card, 3);
        Pad(card, 16, 14);
        page.AddView(card);

        var hero = Row(card);
        var info = Stack(); hero.AddView(info, Weight());
        var titleView = Text((isBlank ? "空白存档 · " : "宝可梦 · ") + s.VersionName, 21, Ink, true);
        titleView.SetSingleLine(true); titleView.Ellipsize = Android.Text.TextUtils.TruncateAt.End;
        info.AddView(titleView); Space(info, 4);

        string trainerLine = isBlank
            ? $"训练家　{s.Save.OT}"
            : $"训练家　{s.Save.OT}　·　ID {s.Save.DisplayTID}";
        info.AddView(Tnum(Text(trainerLine, 13, Muted)));

        if (isBlank)
        {
            Space(info, 8);
            var hint = Text("点按导入本地存档　›", 12, tint, true);
            hint.Background = Shape(Blend(CardBg, tint, IsDark ? 0.25f : 0.12f), 100);
            Pad(hint, 10, 5);
            info.AddView(hint, new LinearLayout.LayoutParams(-2, -2));
        }
        else
        {
            Space(info, 6);
            var metaRow = Row(info);
            Color gColor = isFemale ? Color.Rgb(225, 82, 118) : Color.Rgb(59, 91, 219);
            var genderPill = Text(isFemale ? "女训练家" : "男训练家", 11, Color.White, true);
            genderPill.Background = Shape(gColor, 100);
            Pad(genderPill, 8, 3);
            metaRow.AddView(genderPill);
            if (!string.IsNullOrEmpty(s.FileName))
            {
                Space(metaRow, 6);
                var fileTxt = Text(s.FileName, 12, Muted);
                fileTxt.SetSingleLine(true); fileTxt.Ellipsize = Android.Text.TextUtils.TruncateAt.End;
                metaRow.AddView(fileTxt);
            }
        }

        Space(hero, 10);
        var frame = new FrameLayout(this) { Background = Shape(Blend(CardBg, tint, IsDark ? 0.22f : 0.10f), isBlank ? 100 : 18, Blend(Line, tint, 0.35f)) };
        int size = Dp(isBlank ? 74 : 82);
        hero.AddView(frame, size, size);
        var img = new ImageView(this);
        img.SetScaleType(ImageView.ScaleType.FitCenter);
        if (isBlank)
        {
            img.SetImageResource(Resource.Drawable.archive_mark);
            Pad(img, 10, 10);
        }
        else if (TrainerPortrait(s.Save) is { } sprite)
        {
            img.SetImageBitmap(sprite);
            Pad(img, 2, 2);
        }
        else
        {
            img.SetImageResource(Resource.Drawable.archive_mark);
            Pad(img, 10, 10);
        }
        frame.AddView(img);

        // Trainer Passport quick metrics strip for opened saves
        if (!isBlank)
        {
            Space(card, 10);
            var strip = Row(card);
            strip.Background = Shape(Blend(CardBg, tint, IsDark ? 0.14f : 0.06f), 11);
            Pad(strip, 10, 6);
            int boxEntities = 0;
            if (s.Save.HasBox)
                for (int b = 0; b < s.Save.BoxCount; b++)
                    for (int i = 0; i < s.Save.BoxSlotCount; i++)
                        if (s.Save.GetBoxSlotAtIndex(b, i).Species != 0) boxEntities++;
            var parts = new List<string>();
            if (s.Save.HasParty) parts.Add($"队伍 {s.Save.PartyCount}/6");
            if (s.Save.HasBox) parts.Add($"盒子 {boxEntities} 只");
            if (s.Save.State.Exportable) parts.Add($"₽ {s.Save.Money:N0}");
            strip.AddView(Tnum(Text(string.Join("　·　", parts), 12, Muted, true)), Weight());
            strip.AddView(Chevron());
        }
    }

    void StyleStatusBadge(TextView badge, bool? passed, string statusText)
    {
        badge.Text = statusText;
        Color fg = passed == true ? OkFg : passed == false ? BadFg : WarnFg;
        Color bg = passed == true ? OkBg : passed == false ? BadBg : WarnBg;
        badge.SetTextColor(fg);
        badge.Background = new RippleDrawable(ColorStateList.ValueOf(RippleColor), Shape(bg, 100), null);
    }

    static string Types(PKM pk)
    {
        var pi = pk.PersonalInfo;
        var names = SaveSession.Names.Types;
        string Name(byte id)
        {
            int i = NormalizeType(pk, id);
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
        Drawable bg = selectedSource
            ? Shape(Tint, 15, Accent, 2)
            : empty
                ? DashedShape(Blend(Paper, CardBg, 0.35f), 15, Line)
                : CardSurface(15);
        Touch(card, () => Choose(pos), bg);
        if (!empty) Elevate(card, compact ? 1 : 2);
        Pad(card, compact ? 4 : 12, compact ? 7 : 10);
        if (compact) parent.AddView(card, Weight()); else parent.AddView(card);
        string name = empty ? "空位" : MemberName(pk);
        string level = empty ? "" : $"Lv.{pk.CurrentLevel}";
        card.ContentDescription = $"{pos}，{name} {level}";

        if (!empty)
        {
            var iconWrap = new FrameLayout(this);
            var icon = Picture(pk);
            if (!compact) icon.Background = Shape(Blend(SurfaceAlt, TypeColor(NormalizeType(pk, pk.PersonalInfo.Type1)), IsDark ? 0.25f : 0.14f), 14);
            int size = Dp(compact ? 42 : 52);
            iconWrap.AddView(icon, new FrameLayout.LayoutParams(size, size));
            if (pk.IsShiny && OverlayBitmap("ov_shiny", Resource.Drawable.overlay_rare_icon) is { } shinyBmp)
            {
                var iv = new ImageView(this);
                iv.SetImageBitmap(shinyBmp);
                int s = Dp(compact ? 14 : 16);
                iconWrap.AddView(iv, new FrameLayout.LayoutParams(s, s, GravityFlags.Top | GravityFlags.End));
            }
            if (pk is IAlphaReadOnly { IsAlpha: true } && OverlayBitmap("ov_alpha", Resource.Drawable.overlay_alpha) is { } alphaBmp)
            {
                var iv = new ImageView(this);
                iv.SetImageBitmap(alphaBmp);
                int s = Dp(compact ? 14 : 16);
                iconWrap.AddView(iv, new FrameLayout.LayoutParams(s, s, GravityFlags.Top | GravityFlags.Start));
            }
            if (pk.HeldItem > 0 && OverlayBitmap("ov_item", Resource.Drawable.overlay_helditem) is { } itemBmp)
            {
                var iv = new ImageView(this);
                iv.SetImageBitmap(itemBmp);
                int s = Dp(compact ? 14 : 16);
                iconWrap.AddView(iv, new FrameLayout.LayoutParams(s, s, GravityFlags.Bottom | GravityFlags.End));
            }
            card.AddView(iconWrap, size, size);
        }
        else
        {
            var plus = Text("＋", 19, Muted); plus.Gravity = GravityFlags.Center;
            int size = Dp(compact ? 36 : 46); card.AddView(plus, size, size);
        }

        if (compact)
        {
            var title = Text(empty ? $"空位 {pos.Index + 1}" : name, 12, empty ? Muted : Ink, !empty);
            title.SetSingleLine(true); title.Ellipsize = Android.Text.TextUtils.TruncateAt.End;
            title.Gravity = GravityFlags.Center; card.AddView(title, -1, -2);
            string sub = empty ? " " : pk.IsEgg ? "蛋" : level;
            card.AddView(Tnum(Text(sub, 11, pk.IsEgg ? WarnFg : Muted)));
        }
        else
        {
            Space(card, 12); var info = Stack(); card.AddView(info, Weight());
            info.AddView(Text(name + (pk.IsEgg ? " · 蛋" : ""), 16, Ink, true));
            if (empty)
            {
                info.AddView(Text("点按创建或导入宝可梦", 12, Muted));
            }
            else
            {
                Space(info, 4);
                var pills = Row(info);
                AddTypePills(pills, pk, true);
            }
            Space(card, 6);
            if (!empty)
            {
                var lv = Tnum(Text(level, 12, Accent, true)); lv.Background = Shape(Tint, 100); Pad(lv, 10, 4); card.AddView(lv);
            }
        }
    }

    Dialog CreateBottomSheet(string title, View body, bool includeCancel = true, Action? onPositive = null, string? positiveCaption = null)
    {
        var dialog = new Dialog(this);
        dialog.RequestWindowFeature((int)WindowFeatures.NoTitle);
        var root = Stack();
        root.Background = SheetShape(CardBg, 24);
        Pad(root, 16, 10);

        // Drag handle bar
        var handleWrap = new LinearLayout(this) { Orientation = Orientation.Horizontal };
        handleWrap.SetGravity(GravityFlags.CenterHorizontal);
        var handle = new View(this) { Background = Shape(Line, 100) };
        handleWrap.AddView(handle, Dp(36), Dp(4));
        root.AddView(handleWrap);
        Space(root, 10);

        if (!string.IsNullOrEmpty(title))
        {
            root.AddView(Text(title, 18, Ink, true));
            Space(root, 10);
        }

        root.AddView(body, new LinearLayout.LayoutParams(-1, 0, 1));

        if (includeCancel || onPositive != null)
        {
            Space(root, 12);
            var bar = Row(root);
            if (includeCancel)
                bar.AddView(ButtonFor(onPositive != null ? "取消" : "关闭", () => dialog.Dismiss()), Weight());
            if (onPositive != null)
            {
                if (includeCancel) Space(bar, 8);
                bar.AddView(ButtonFor(positiveCaption ?? "确定", () => { dialog.Dismiss(); Guard(onPositive); }, true), Weight());
            }
        }
        Space(root, 6);

        dialog.SetContentView(root);
        if (dialog.Window is { } w)
        {
            w.SetBackgroundDrawable(new ColorDrawable(Color.Transparent));
            w.SetLayout(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent);
            w.SetGravity(GravityFlags.Bottom);
            w.SetSoftInputMode(SoftInput.AdjustResize);
            w.SetWindowAnimations(Resource.Style.PocketSheetAnim);
        }
        return dialog;
    }
}
