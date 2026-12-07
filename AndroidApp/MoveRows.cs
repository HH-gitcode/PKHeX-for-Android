using Android.Graphics;
using Android.Views;
using Android.Widget;
using PKHeX.Core;

namespace PocketAndroid;

public sealed partial class MainActivity
{
    static readonly int[] TypeIcons = [global::AndroidApp.Resource.Drawable.type_icon_00, global::AndroidApp.Resource.Drawable.type_icon_01, global::AndroidApp.Resource.Drawable.type_icon_02, global::AndroidApp.Resource.Drawable.type_icon_03, global::AndroidApp.Resource.Drawable.type_icon_04, global::AndroidApp.Resource.Drawable.type_icon_05, global::AndroidApp.Resource.Drawable.type_icon_06, global::AndroidApp.Resource.Drawable.type_icon_07, global::AndroidApp.Resource.Drawable.type_icon_08, global::AndroidApp.Resource.Drawable.type_icon_09, global::AndroidApp.Resource.Drawable.type_icon_10, global::AndroidApp.Resource.Drawable.type_icon_11, global::AndroidApp.Resource.Drawable.type_icon_12, global::AndroidApp.Resource.Drawable.type_icon_13, global::AndroidApp.Resource.Drawable.type_icon_14, global::AndroidApp.Resource.Drawable.type_icon_15, global::AndroidApp.Resource.Drawable.type_icon_16, global::AndroidApp.Resource.Drawable.type_icon_17, global::AndroidApp.Resource.Drawable.type_icon_99];

    void MoveIcon(TextView view, int id, EntityContext context)
    {
        int type = MoveInfo.GetType((ushort)id, context);
        var image = id > 0 && (uint)type < TypeIcons.Length ? GetDrawable(TypeIcons[type]) : null;
        image?.SetBounds(0, 0, Dp(23), Dp(23));
        view.SetCompoundDrawables(image, null, null, null);
        view.CompoundDrawablePadding = Dp(9);
    }

    sealed class MoveRows(MainActivity owner, List<ComboItem> items, LegalMoveInfo legal, EntityContext context)
        : ArrayAdapter<string>(owner, Android.Resource.Layout.SimpleListItem1, items.Select(i => i.Text).ToArray())
    {
        public override View GetView(int position, View? recycled, ViewGroup parent)
        {
            var row = (TextView)base.GetView(position, recycled, parent);
            var item = items[position];
            bool learned = item.Value > 0 && legal.CanLearn((ushort)item.Value);
            row.SetBackgroundColor(learned ? Color.Rgb(230, 245, 235) : Color.White);
            row.SetTextColor(learned ? Color.Rgb(29, 88, 55) : Ink);
            row.ContentDescription = item.Text + (learned ? "，可学" : "");
            owner.MoveIcon(row, item.Value, context);
            return row;
        }
    }
}
