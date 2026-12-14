package org.droidlink.mobile;

import android.content.*;
import android.database.*;
import android.net.Uri;
import android.os.Binder;
import android.os.SystemClock;

/** An opt-in, volatile interlock. Process death revokes the grant. */
public final class Status extends ContentProvider {
    static volatile String challenge="";
    static volatile String target="";
    static volatile long until=0;
    static boolean active(){return until>SystemClock.elapsedRealtime() && !challenge.isEmpty();}
    @Override public boolean onCreate(){return true;}
    @Override public Cursor query(Uri uri,String[] fields,String filter,String[] args,String sort){
        if(Binder.getCallingUid()!=2000) throw new SecurityException("Shell only");
        MatrixCursor c=new MatrixCursor(new String[]{"grant"});
        c.addRow(new Object[]{active()?challenge:"off"});
        return c;
    }
    @Override public String getType(Uri uri){return null;}
    @Override public Uri insert(Uri uri,ContentValues v){throw new UnsupportedOperationException();}
    @Override public int delete(Uri uri,String f,String[] args){throw new UnsupportedOperationException();}
    @Override public int update(Uri uri,ContentValues v,String f,String[] args){throw new UnsupportedOperationException();}
}
