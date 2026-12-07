using Android.Content;
using Android.Provider;
using Uri = Android.Net.Uri;

namespace PocketAndroid;

public sealed partial class MainActivity
{
    string pendingExportName = "";

    async Task WritePending(Uri uri)
    {
        using var input = File.OpenRead(snapshot + ".export");
        using var output = ContentResolver!.OpenOutputStream(uri,"wt") ?? throw new IOException("无法创建导出文件。");
        await input.CopyToAsync(output);
        await output.FlushAsync();
    }

    void ExportFinished(int request,string message)
    {
        File.Delete(snapshot + ".export");
        if(request == WriteSave) session?.MarkExported();
        if(request != WriteDraft) Home();
        Notice(message);
    }

    async void SaveDownload(int request)
    {
        if (busy || !OperatingSystem.IsAndroidVersionAtLeast(29)) return;
        busy = true;
        Uri? pending = null;
        try
        {
            using var values = new ContentValues();
            values.Put("_display_name", Path.GetFileName(pendingExportName));
            values.Put("mime_type", "application/octet-stream");
            values.Put("relative_path", "Download/PKHeX/");
            values.Put("is_pending", 1);
            pending = ContentResolver!.Insert(MediaStore.Downloads.ExternalContentUri!, values)
                ?? throw new IOException("无法在下载目录创建文件。");
            await WritePending(pending);
            values.Clear(); values.Put("is_pending",0);
            if (ContentResolver.Update(pending,values,null,null) != 1) throw new IOException("未能完成导出。");
            var savedName = DisplayName(pending);
            pending = null;
            ExportFinished(request, $"已保存到 下载/PKHeX/{savedName}");
        }
        catch (Exception ex) { Error(ex.Message); }
        finally
        {
            busy = false;
            if (pending != null)
            {
                try { ContentResolver!.Delete(pending,null,null); }
                catch (Exception ex) { Android.Util.Log.Warn("PocketEditor", ex.Message); }
            }
        }
    }
}
