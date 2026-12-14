package org.example.counter.droidlinktest;

import android.app.Activity;
import android.content.BroadcastReceiver;
import android.content.Context;
import android.content.Intent;
import android.content.IntentFilter;
import android.content.pm.ApplicationInfo;
import android.os.Build;
import android.view.View;
import android.widget.Button;
import android.widget.TextView;

/**
 * Include only in a dedicated, developer-owned offline test flavor.
 * Dispatch an approved semantic click in this process, never an Android-wide input event.
 */
public final class TestActions extends BroadcastReceiver {
    private final Activity host;
    private final TextView state;
    /** A hardcoded edge in the test flavor, independent of any incoming message. */
    public static final class Edge {
        final String before, name, after;
        final Button button;
        public Edge(String before, String name, Button button, String after) {
            this.before = before;
            this.name = name;
            this.button = button;
            this.after = after;
        }
    }

    private final Edge[] edges;
    private final String action;
    private boolean registered;

    public TestActions(Activity host, TextView state, Edge... edges) {
        this.host = host;
        this.state = state;
        this.edges = edges.clone();
        action = host.getPackageName() + ".DROIDLINK_QA_V1";
    }

    public void enable() {
        int flags = ApplicationInfo.FLAG_DEBUGGABLE | ApplicationInfo.FLAG_TEST_ONLY;
        if (registered || (host.getApplicationInfo().flags & flags) != flags
                || !host.getPackageName().endsWith(".droidlinktest")) return;
        // API 33+ requires RECEIVER_EXPORTED (0x2) for the shell sender; DUMP still gates dispatch.
        host.registerReceiver(this, new IntentFilter(action), "android.permission.DUMP", null,
                Build.VERSION.SDK_INT >= 33 ? 2 : 0);
        registered = true;
    }

    public void disable() {
        if (registered) host.unregisterReceiver(this);
        registered = false;
    }

    private boolean visible(View view) {
        return view.isAttachedToWindow() && view.isShown() && view.isEnabled()
                && view.getRootView() == host.getWindow().getDecorView();
    }

    @Override public void onReceive(Context context, Intent intent) {
        if (!isOrderedBroadcast() || !registered || !action.equals(intent.getAction())
                || !host.getPackageName().equals(intent.getPackage()) || !host.hasWindowFocus()
                || host.isFinishing() || host.isDestroyed() || !visible(state)) return;
        String before = intent.getStringExtra("before");
        String next = intent.getStringExtra("after");
        String name = intent.getStringExtra("action");
        if (before == null || next == null || name == null
                || !("droidlink.test.state." + before).equals(state.getContentDescription())) return;
        Button selected = null;
        for (Edge edge : edges) {
            if (edge.before.equals(before) && edge.name.equals(name) && edge.after.equals(next)) {
                Button button = edge.button;
                if (selected != null || !visible(button) || !button.isClickable()
                        || !("droidlink.test.action." + edge.name).equals(button.getContentDescription())) return;
                selected = button;
            }
        }
        if (selected != null && selected.performClick()
                && ("droidlink.test.state." + next).equals(state.getContentDescription())) {
            setResultCode(2026);
        }
    }
}
