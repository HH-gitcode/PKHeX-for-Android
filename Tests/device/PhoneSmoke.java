package io.github.pocketeditor.tests;

import android.app.*;
import android.content.*;
import android.net.Uri;
import android.os.Bundle;
import android.view.*;
import android.widget.*;
import java.io.File;
import java.util.ArrayList;
import java.util.List;
import java.util.concurrent.atomic.AtomicReference;

/** Run on a USB test phone with White-test.sav in the target app's cache. */
public class PhoneSmoke extends Instrumentation {
    private Activity activity;
    private File cache;
    @Override public void onCreate(Bundle args) { super.onCreate(args); start(); }

    private List<View> children(View v) {
        List<View> all = new ArrayList<>();
        all.add(v);
        if (v instanceof ViewGroup) {
            ViewGroup g = (ViewGroup)v;
            for (int i = 0; i < g.getChildCount(); i++) all.addAll(children(g.getChildAt(i)));
        }
        return all;
    }
    private View find(String text) {
        for (View v : children(activity.getWindow().getDecorView()))
            if (v instanceof TextView && ((TextView)v).getText().toString().contains(text)) return v;
        return null;
    }
    private void waitFor(String s) throws Exception {
        for (int i = 0; i < 100; i++) {
            AtomicReference<View> hit = new AtomicReference<>();
            runOnMainSync(() -> hit.set(find(s)));
            if (hit.get() != null) return;
            Thread.sleep(150);
        }
        throw new Exception("Missing view: "+s);
    }
    private void click(String text) throws Exception {
        waitFor(text);
        runOnMainSync(() -> {
            View target = find(text);
            while (!target.isClickable() && target.getParent() instanceof View)
                target = (View)target.getParent();
            target.performClick();
        });
        waitForIdleSync();
    }
    private ActivityMonitor picker(String action, File file) {
        Intent result = new Intent().setData(Uri.fromFile(file));
        return addMonitor(new IntentFilter(action), new ActivityResult(Activity.RESULT_OK,result),true);
    }
    @Override public void onStart() {
        Bundle report = new Bundle();
        try {
            Context ctx = getTargetContext();
            cache = ctx.getCacheDir();
            Intent launch = ctx.getPackageManager().getLaunchIntentForPackage(ctx.getPackageName());
            launch.addFlags(Intent.FLAG_ACTIVITY_NEW_TASK | Intent.FLAG_ACTIVITY_CLEAR_TASK);
            activity = startActivitySync(launch);
            ActivityMonitor open = picker(Intent.ACTION_OPEN_DOCUMENT,new File(cache,"White-test.sav"));
            click("打开存档"); waitFor("风妖精"); removeMonitor(open);
            // The dialog belongs to this activity and lives in a separate window.
            click("风妖精");
            java.util.concurrent.atomic.AtomicBoolean chosen = new java.util.concurrent.atomic.AtomicBoolean();
            runOnMainSync(() -> {
                for (View root : WindowInspectorCompat.roots()) {
                    for (View v : children(root)) {
                        if (v instanceof ListView) {
                            ListView l=(ListView)v;
                            if (l.getCount()>0 && "编辑".equals(l.getItemAtPosition(0).toString())) {
                                l.performItemClick(l.getChildAt(0),0,l.getAdapter().getItemId(0)); chosen.set(true); return;
                            }
                        }
                    }
                }
            });
            if (!chosen.get()) throw new Exception("Edit menu unavailable");
            waitFor("应用到当前位置");
            runOnMainSync(() -> {
                for (View v : children(activity.getWindow().getDecorView()))
                    if (v instanceof EditText && ((EditText)v).getText().toString().equals("53")) {
                        ((EditText)v).setText("54"); return;
                    }
            });
            click("应用到当前位置"); waitFor("Lv.54"); waitFor("请导出存档副本");
            File out = new File(cache,"White-phone-edited.sav");
            ActivityMonitor write = picker(Intent.ACTION_CREATE_DOCUMENT,out);
            click("导出存档副本");
            for (int i=0; i<100 && out.length()==0; i++) Thread.sleep(100);
            removeMonitor(write);
            if (out.length()==0) throw new Exception("No phone save output");
            report.putString("result","White: party -> level 53 to 54 -> save exported");
            finish(Activity.RESULT_OK,report);
        } catch(Throwable e) {
            report.putString("error",android.util.Log.getStackTraceString(e));
            finish(Activity.RESULT_CANCELED,report);
        }
    }
    private static class WindowInspectorCompat {
        static List<View> roots() { return android.view.inspector.WindowInspector.getGlobalWindowViews(); }
    }
}
