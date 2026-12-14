package org.example.counter.droidlinktest;

import android.app.Activity;
import android.os.Bundle;
import android.widget.Button;
import android.widget.LinearLayout;
import android.widget.TextView;

/** An independent, offline developer test build. No accounts, permissions, persistence or network. */
public final class Counter extends Activity {
    private TestActions test;

    @Override public void onCreate(Bundle saved) {
        super.onCreate(saved);
        LinearLayout root = new LinearLayout(this);
        root.setOrientation(LinearLayout.VERTICAL);
        root.setPadding(48, 150, 48, 48);
        TextView state = new TextView(this);
        state.setTextSize(25);
        state.setText("Items: 0");
        state.setContentDescription("droidlink.test.state.empty");
        root.addView(state);
        Button increment = new Button(this);
        increment.setText("Add a test item");
        increment.setContentDescription("droidlink.test.action.increment");
        increment.setOnClickListener(v -> {
            state.setText("Items: 1");
            state.setContentDescription("droidlink.test.state.added");
        });
        root.addView(increment);
        Button reset = new Button(this);
        reset.setText("Clear the test counter");
        reset.setContentDescription("droidlink.test.action.reset");
        reset.setOnClickListener(v -> {
            state.setText("Items: 0");
            state.setContentDescription("droidlink.test.state.cleared");
        });
        root.addView(reset);
        setContentView(root);
        test = new TestActions(this, state,
                new TestActions.Edge("empty", "increment", increment, "added"),
                new TestActions.Edge("added", "reset", reset, "cleared"));
    }

    @Override protected void onResume() { super.onResume(); test.enable(); }
    @Override protected void onPause() { test.disable(); super.onPause(); }
}
