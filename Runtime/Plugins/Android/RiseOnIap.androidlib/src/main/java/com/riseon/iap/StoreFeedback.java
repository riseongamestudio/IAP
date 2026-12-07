package com.riseon.iap;

import android.app.Activity;
import android.media.AudioAttributes;
import android.media.AudioManager;
import android.media.SoundPool;
import android.os.Build;
import android.provider.Settings;
import android.util.Log;
import android.view.HapticFeedbackConstants;
import android.view.View;

/** Feedback for one fake payment sheet. All View/SoundPool operations stay on the UI thread. */
public final class StoreFeedback {
    private final Activity activity;
    private final int[] sounds = new int[3];
    private volatile int state;
    private SoundPool pool;
    private AudioManager audio;
    private View view;
    private int loaded;
    private boolean closed;

    public StoreFeedback(Activity activity, String[] paths) {
        this.activity = activity;
        activity.runOnUiThread(() -> {
            if (closed) return;
            try {
                view = activity.getWindow().getDecorView();
                audio = (AudioManager) activity.getSystemService(Activity.AUDIO_SERVICE);
                pool = new SoundPool.Builder().setMaxStreams(1).setAudioAttributes(
                    new AudioAttributes.Builder().setUsage(AudioAttributes.USAGE_ASSISTANCE_SONIFICATION)
                        .setContentType(AudioAttributes.CONTENT_TYPE_SONIFICATION).build()).build();
                pool.setOnLoadCompleteListener((soundPool, id, status) -> {
                    if (closed) return;
                    if (status != 0) {
                        state = -1;
                        Log.e("RiseOnIap", "Fake store sound load failed: " + status);
                    } else if (++loaded == sounds.length && state == 0) state = 1;
                });
                for (int i = 0; i < sounds.length; i++) {
                    sounds[i] = pool.load(paths[i], 1);
                    if (sounds[i] == 0) throw new IllegalStateException("SoundPool rejected " + paths[i]);
                }
            } catch (RuntimeException error) {
                state = -1;
                Log.e("RiseOnIap", "Fake store feedback preparation failed", error);
            }
        });
    }

    public int status() { return state; }

    public void prepare() {
        // Samples and the View are already retained; Android has no View haptic prepare API.
    }

    public void play(int cue) {
        activity.runOnUiThread(() -> {
            if (closed || state != 1) return;
            if (audio.getRingerMode() == AudioManager.RINGER_MODE_NORMAL &&
                (cue != 0 || Settings.System.getInt(activity.getContentResolver(), Settings.System.SOUND_EFFECTS_ENABLED, 0) != 0)) {
                if (pool.play(sounds[cue], 1, 1, 1, 0, 1) == 0)
                    Log.e("RiseOnIap", "Fake store sound playback failed");
            }
            if (cue != 0) {
                int effect = Build.VERSION.SDK_INT >= 30
                    ? (cue == 1 ? HapticFeedbackConstants.CONFIRM : HapticFeedbackConstants.REJECT)
                    : (cue == 1 ? HapticFeedbackConstants.VIRTUAL_KEY : HapticFeedbackConstants.LONG_PRESS);
                view.performHapticFeedback(effect);
            }
        });
    }

    public void close() {
        activity.runOnUiThread(() -> {
            closed = true;
            if (pool != null) {
                pool.setOnLoadCompleteListener(null);
                pool.release();
                pool = null;
            }
            view = null;
        });
    }
}
