package dev.bifigames.quicktrick;

import android.app.Activity;
import android.util.Log;
import androidx.credentials.ClearCredentialStateRequest;
import androidx.credentials.CredentialManager;
import androidx.credentials.CredentialManagerCallback;
import androidx.credentials.GetCredentialRequest;
import androidx.credentials.GetCredentialResponse;
import androidx.credentials.exceptions.ClearCredentialException;
import androidx.credentials.exceptions.GetCredentialCancellationException;
import androidx.credentials.exceptions.GetCredentialException;
import com.google.android.libraries.identity.googleid.GetSignInWithGoogleOption;
import com.google.android.libraries.identity.googleid.GoogleIdTokenCredential;

/** Lets the player choose one of the phone's Google accounts. */
public final class GoogleLogin {
    /** Called once, on any thread. No argument is ever null: Unity finds the C# method by the types of what it gets. */
    public interface Answer {
        /** The account's ID token, or an empty text if there is none. */
        void done(String token, boolean closedByPlayer);
    }

    /** Opens Google's dialog. The client id is the one of the web version: it says who the token is for, which is Firebase. */
    public static void ask(Activity activity, String webClientId, Answer answer) {
        GetCredentialRequest request = new GetCredentialRequest.Builder()
            .addCredentialOption(new GetSignInWithGoogleOption.Builder(webClientId).build())
            .build();
        CredentialManager.create(activity).getCredentialAsync(activity, request, null, Runnable::run,
            new CredentialManagerCallback<GetCredentialResponse, GetCredentialException>() {
                @Override public void onResult(GetCredentialResponse response) {
                    String token = "";
                    try {
                        token = GoogleIdTokenCredential.createFrom(response.getCredential().getData()).getIdToken();
                    } catch (Exception e) {
                        Log.w("GoogleLogin", "Answer not understood", e);
                    }
                    answer.done(token, false);
                }

                @Override public void onError(GetCredentialException e) {
                    // Google also calls it closed if it does not know the app's signing key: the message tells, see docs/server.md.
                    Log.w("GoogleLogin", e.getType() + ": " + e.getMessage());
                    answer.done("", e instanceof GetCredentialCancellationException);
                }
            });
    }

    /** After signing out: the next login offers all accounts again. */
    public static void forget(Activity activity) {
        CredentialManager.create(activity).clearCredentialStateAsync(new ClearCredentialStateRequest(), null, Runnable::run,
            new CredentialManagerCallback<Void, ClearCredentialException>() {
                @Override public void onResult(Void nothing) { }

                @Override public void onError(ClearCredentialException e) {
                    Log.w("GoogleLogin", "Not forgotten: " + e.getMessage());
                }
            });
    }
}
