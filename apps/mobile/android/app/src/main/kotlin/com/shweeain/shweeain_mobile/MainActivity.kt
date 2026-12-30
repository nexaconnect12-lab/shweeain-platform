package com.shweeain.shweeain_mobile

import android.app.NotificationChannel
import android.app.NotificationManager
import android.content.ActivityNotFoundException
import android.content.Intent
import android.net.Uri
import android.os.Build
import android.os.Bundle
import android.provider.Settings
import io.flutter.embedding.android.FlutterActivity
import io.flutter.embedding.engine.FlutterEngine
import io.flutter.plugin.common.MethodChannel

class MainActivity : FlutterActivity() {
    /** A website link that the app has not taken yet (LinkActivity.kt, lib/core/routing/link_source.dart). */
    private var link: String? = null
    private var links: MethodChannel? = null

    override fun onCreate(savedInstanceState: Bundle?) {
        // Coming back from the list of recent apps repeats the first intent: an old link must not open again.
        val again = savedInstanceState != null || intent.flags and Intent.FLAG_ACTIVITY_LAUNCHED_FROM_HISTORY != 0
        if (!again) link = linkOf(intent)
        super.onCreate(savedInstanceState)
    }

    override fun onNewIntent(intent: Intent) {
        super.onNewIntent(intent)
        link = linkOf(intent) ?: return
        links?.invokeMethod("arrived", null)
    }

    private fun linkOf(intent: Intent) = if (intent.action == Intent.ACTION_VIEW) intent.dataString else null

    override fun configureFlutterEngine(flutterEngine: FlutterEngine) {
        super.configureFlutterEngine(flutterEngine)
        createNotificationChannel()
        // Our page in the phone's notification settings (lib/features/notifications/data/push_registrar.dart).
        MethodChannel(flutterEngine.dartExecutor.binaryMessenger, "shweeain/notifications").setMethodCallHandler { call, result ->
            when (call.method) {
                "openSettings" -> result.success(open(notificationSettings()))
                "openAppSettings" -> result.success(open(appSettings()))
                else -> result.notImplemented()
            }
        }
        links = MethodChannel(flutterEngine.dartExecutor.binaryMessenger, "shweeain/links").apply {
            setMethodCallHandler { call, result ->
                if (call.method == "take") result.success(link.also { link = null }) else result.notImplemented()
            }
        }
        // The installed version (lib/core/app_info/app_version.dart).
        MethodChannel(flutterEngine.dartExecutor.binaryMessenger, "shweeain/app_info").setMethodCallHandler { call, result ->
            when (call.method) {
                "version" -> result.success(version())
                // Our page in Google Play (app_update.dart); its website where the Play app is missing.
                "openStore" -> result.success(
                    open(store("market://details?id=$packageName")) ||
                        open(store("https://play.google.com/store/apps/details?id=$packageName")),
                )
                else -> result.notImplemented()
            }
        }
        // Opens a page of our website in the browser, or a chat link in WhatsApp (lib/core/share/web_page.dart). Answers false when nothing can.
        MethodChannel(flutterEngine.dartExecutor.binaryMessenger, "shweeain/web_page").setMethodCallHandler { call, result ->
            if (call.method != "open") {
                result.notImplemented()
                return@setMethodCallHandler
            }
            val page = Uri.parse(call.arguments as? String ?: "")
            if (page.scheme != "https" && page.scheme != "http") {
                result.success(false)
                return@setMethodCallHandler
            }
            try {
                startActivity(Intent(Intent.ACTION_VIEW, page).addCategory(Intent.CATEGORY_BROWSABLE))
                result.success(true)
            } catch (_: ActivityNotFoundException) {
                result.success(false)
            }
        }
    }

    private fun store(page: String) = Intent(Intent.ACTION_VIEW, Uri.parse(page))

    private fun version(): String {
        val info = packageManager.getPackageInfo(packageName, 0)
        @Suppress("DEPRECATION")
        val build = if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.P) info.longVersionCode else info.versionCode.toLong()
        return "${info.versionName} ($build)"
    }

    /** The channel named in AndroidManifest.xml; making it again only updates its name (the phone's language). */
    private fun createNotificationChannel() {
        if (Build.VERSION.SDK_INT < Build.VERSION_CODES.O) return
        val channel = NotificationChannel(
            getString(R.string.notification_channel_id),
            getString(R.string.notification_channel_name),
            NotificationManager.IMPORTANCE_HIGH,
        )
        getSystemService(NotificationManager::class.java).createNotificationChannel(channel)
    }

    private fun notificationSettings() = if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.O) {
        Intent(Settings.ACTION_APP_NOTIFICATION_SETTINGS).putExtra(Settings.EXTRA_APP_PACKAGE, packageName)
    } else {
        appSettings()
    }

    /** The phone's page about this app: battery use, and on some phones starting by itself. */
    private fun appSettings() =
        Intent(Settings.ACTION_APPLICATION_DETAILS_SETTINGS, Uri.fromParts("package", packageName, null))

    private fun open(settings: Intent): Boolean = try {
        startActivity(settings)
        true
    } catch (_: ActivityNotFoundException) {
        false
    }
}
