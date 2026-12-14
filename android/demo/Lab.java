package org.droidlink.demo;

import android.app.Activity;
import android.os.Bundle;
import android.graphics.Typeface;
import android.view.*;
import android.widget.*;
import android.text.InputType;
import android.util.Log;

/** Deliberately offline fixture. No accounts, network, storage or runtime permissions. */
public final class Lab extends Activity {
    private LinearLayout root;
    private EditText alias;
    private TextView result;
    private static final int INK=0xff162441, BLUE=0xff335bde;
    private int dp(int n) { return Math.round(n * getResources().getDisplayMetrics().density); }
    private <T extends TextView> T row(T view, String text, int size, int color, int space) {
        view.setText(text);
        view.setTextSize(size);
        view.setTextColor(color);
        LinearLayout.LayoutParams lp = new LinearLayout.LayoutParams(-1,-2);
        lp.topMargin = dp(space);
        root.addView(view,lp);
        return view;
    }
    private Button button(String label, String id, int bg, View.OnClickListener onClick) {
        Button b = row(new Button(this),label,17,bg==BLUE?0xffffffff:INK,14);
        b.setAllCaps(false);
        b.setContentDescription(id);
        b.setBackgroundColor(bg);
        b.setMinHeight(dp(54));
        b.setOnClickListener(onClick);
        return b;
    }
    @Override public void onCreate(Bundle state) {
        super.onCreate(state);
        ScrollView scroll = new ScrollView(this);
        scroll.setBackgroundColor(0xfff6f8ff);
        root = new LinearLayout(this);
        root.setOrientation(LinearLayout.VERTICAL);
        root.setPadding(dp(26),dp(48),dp(26),dp(52));
        root.setFocusableInTouchMode(true);
        root.requestFocus();
        scroll.addView(root);
        setContentView(scroll);
        root.setOnApplyWindowInsetsListener((v,i)->{
            v.setPadding(dp(26),dp(40)+i.getSystemWindowInsetTop(),dp(26),dp(44)+i.getSystemWindowInsetBottom());
            return i;
        });
        row(new TextView(this),"D R O I D L I N K    /    LAB",14,BLUE,12).setTypeface(Typeface.DEFAULT_BOLD);
        row(new TextView(this),"Create a profile",32,INK,30).setTypeface(Typeface.DEFAULT_BOLD);
        row(new TextView(this),"Offline registration test. Use a made-up name. Nothing leaves this app.",16,0xff55617c,10);
        alias = row(new EditText(this),"",20,INK,26);
        alias.setHint("Test alias");
        alias.setContentDescription("alias");
        alias.setSingleLine();
        alias.setInputType(InputType.TYPE_CLASS_TEXT | InputType.TYPE_TEXT_FLAG_NO_SUGGESTIONS);
        alias.setImportantForAutofill(View.IMPORTANT_FOR_AUTOFILL_NO);
        alias.setShowSoftInputOnFocus(false);
        button("Register","register",BLUE,v->{
            boolean ok = alias.getText().toString().matches("[A-Za-z0-9]{3,24}");
            result.setText(ok?"Registration passed":"Use 3 to 24 letters or digits");
            result.setTextColor(ok?0xff017754:0xffb53441);
            Log.i("DroidLinkLab",ok?"registration passed":"validation failed");
        });
        button("Reset test","reset",0xffe6ebff,v->reset());
        result=row(new TextView(this),"Ready for input",18,INK,22);
        result.setContentDescription("status");
        result.setAccessibilityLiveRegion(View.ACCESSIBILITY_LIVE_REGION_POLITE);
        row(new TextView(this),"Regression fixture   •   01",13,0xff637191,38);
        // Keep the failure path explicit and separate from normal test runs.
        button("Trigger test crash","crash",0xfffce4e5,v->{throw new IllegalStateException("Lab failure requested");});
        if(state!=null){alias.setText(state.getString("alias",""));result.setText(state.getString("status","Ready for input"));}
    }
    private void reset(){ alias.setText(""); result.setText("Ready for input"); result.setTextColor(INK); }
    @Override protected void onSaveInstanceState(Bundle out){
        super.onSaveInstanceState(out);
        out.putString("alias",alias.getText().toString());
        out.putString("status",result.getText().toString());
    }
}
