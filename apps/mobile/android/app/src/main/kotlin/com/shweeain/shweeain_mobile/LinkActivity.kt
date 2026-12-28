package com.shweeain.shweeain_mobile

import android.app.Activity
import android.content.Intent
import android.os.Bundle

/**
 * Takes a link to a room on our website (App Link, AndroidManifest.xml) and hands it to the app's one window. Without it
 * Android would start a second copy of the app inside the app that was tapped in, and two copies renewing the same
 * sign-in can end it. Shows nothing itself; what the link may open is decided in lib/core/routing/app_links.dart.
 */
class LinkActivity : Activity() {
    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        startActivity(
            Intent(Intent.ACTION_VIEW, intent.data, this, MainActivity::class.java)
                .addFlags(Intent.FLAG_ACTIVITY_NEW_TASK or Intent.FLAG_ACTIVITY_CLEAR_TOP or Intent.FLAG_ACTIVITY_SINGLE_TOP),
        )
        finish()
    }
}
