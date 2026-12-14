package org.droidlink.mobile;

import android.app.Activity;
import android.content.Intent;
import android.os.*;
import android.view.*;
import android.widget.*;
import java.util.Locale;

public final class Control extends Activity {
    private final boolean de=Locale.getDefault().getLanguage().equals("de");
    private TextView status;
    private Button allow;
    private String tr(String en,String german){return de?german:en;}
    private final Handler timer=new Handler(Looper.getMainLooper());
    private final Runnable tick=new Runnable(){
        public void run(){update();timer.postDelayed(this,1000);}
    };
    private void update(){
        boolean live=Status.active();
        allow.setEnabled(!live&&!Status.challenge.isEmpty());
        String code=Status.challenge.isEmpty()?"":Status.challenge.substring(0,6);
        status.setText((live?tr("Enabled for ","Aktiv für ")+((Status.until-SystemClock.elapsedRealtime())/1000)+" s":
            tr("Paused","Pausiert"))+"\n\n"+Status.target+"\n"+code);
    }
    private void request(Intent i){
        String nonce=i.getStringExtra("challenge"), app=i.getStringExtra("target");
        if(nonce!=null && nonce.matches("[A-F0-9]{32}") && app!=null && app.matches("[a-zA-Z0-9._]{3,180}")){
            Status.until=0;
            Status.challenge=nonce;
            Status.target=app;
        }
        update();
    }
    @Override protected void onNewIntent(Intent i){super.onNewIntent(i);request(i);}
    @Override protected void onResume(){super.onResume();timer.post(tick);}
    @Override protected void onPause(){timer.removeCallbacks(tick);super.onPause();}
    @Override public void onCreate(Bundle state){
        super.onCreate(state);
        getWindow().addFlags(WindowManager.LayoutParams.FLAG_SECURE);
        ScrollView scroll=new ScrollView(this);
        LinearLayout box=new LinearLayout(this);
        box.setOrientation(LinearLayout.VERTICAL);
        box.setBackgroundColor(0xff111c32);
        int p=(int)(getResources().getDisplayMetrics().density*26);
        box.setPadding(p,p*3,p,p*2);
        scroll.addView(box);
        setContentView(scroll);
        TextView title=new TextView(this);
        title.setText("D R O I D L I N K    /    MOBILE");
        title.setTextColor(0xff6ce5c5);
        box.addView(title);
        status=new TextView(this);
        status.setTextSize(24);
        status.setPadding(0,p,0,p);
        box.addView(status);
        TextView help=new TextView(this);
        help.setText(tr("Connect with USB or Wireless debugging first. Request Mobile in Desktop. Check the app and code here before allowing. Reopen this app to stop. Desktop approvals still apply.",
        "Zuerst per USB oder WLAN-Debugging verbinden. Mobile am PC anfordern. App und Code vor der Freigabe prüfen. Zum Stoppen erneut öffnen. Freigaben am PC bleiben erforderlich."));
        help.setTextSize(17);
        help.setPadding(0,0,0,p);
        box.addView(help);
        allow=new Button(this);
        allow.setText(tr("Allow 10 minutes","10 Minuten erlauben"));
        allow.setFilterTouchesWhenObscured(true);
        allow.setOnClickListener(v->{Status.until=SystemClock.elapsedRealtime()+600000;update();});
        box.addView(allow);
        Button stop=new Button(this);
        stop.setText(tr("Stop session","Sitzung stoppen"));
        stop.setBackgroundColor(0xffb83550);
        stop.setOnClickListener(v->{Status.until=0;Status.challenge="";Status.target="";update();});
        box.addView(stop);
        if(state==null)request(getIntent());
    }
}
