package dev.bifigames.quicktrick;

import android.app.Activity;
import android.util.Log;
import com.google.android.play.core.appupdate.AppUpdateManager;
import com.google.android.play.core.appupdate.AppUpdateManagerFactory;
import com.google.android.play.core.appupdate.AppUpdateOptions;
import com.google.android.play.core.install.model.AppUpdateType;
import com.google.android.play.core.install.model.UpdateAvailability;

/** Asks Google Play for a newer version of the app. */
public final class PlayUpdate {
    /** Opens Play's full-screen update dialog if there is an update, or goes on with one that was started. Otherwise does nothing. */
    public static void require(Activity activity) {
        AppUpdateManager manager = AppUpdateManagerFactory.create(activity);
        manager.getAppUpdateInfo()
            .addOnSuccessListener(info -> {
                int state = info.updateAvailability();
                boolean allowed = info.isUpdateTypeAllowed(AppUpdateType.IMMEDIATE);
                Log.i("PlayUpdate", "State " + state + ", version code " + info.availableVersionCode() + ", allowed: " + allowed);
                if (allowed && (state == UpdateAvailability.UPDATE_AVAILABLE
                        || state == UpdateAvailability.DEVELOPER_TRIGGERED_UPDATE_IN_PROGRESS)) {
                    manager.startUpdateFlow(info, activity, AppUpdateOptions.defaultOptions(AppUpdateType.IMMEDIATE));
                }
            })
            // Expected in every copy that is not from Play, and offline. The game goes on.
            .addOnFailureListener(e -> Log.i("PlayUpdate", "No update check: " + e.getMessage()));
    }
}
