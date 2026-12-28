import groovy.json.JsonSlurper
import java.util.Properties

// Release signing comes only from android/key.properties (git-ignored) or CI secrets, never the debug key.
// Without it a release build stays unsigned and cannot be installed or published. scripts/android/new-upload-key.ps1
// makes the file; -P shweeainKeyProperties=<path> names another one (a trial with a throwaway key).
val keyProperties = Properties().apply {
    val file = rootProject.file(providers.gradleProperty("shweeainKeyProperties").getOrElse("key.properties"))
    if (file.exists()) file.inputStream().use(::load)
}

// Push: the Firebase settings of this app, from the git-ignored file the owner downloads from the Firebase console
// (docs/operations/PUSH_SETUP.md). They become the string resources Firebase looks for, as Google's own Gradle plugin
// would make them. Without the file the app is built without push.
val firebaseSettings: Map<String, String> = run {
    val file = project.file(providers.gradleProperty("shweeainFirebaseFile").getOrElse("google-services.json"))
    if (!file.exists()) return@run emptyMap()
    val appId = providers.gradleProperty("shweeainApplicationId").getOrElse("com.toheain.app")
    val json = JsonSlurper().parse(file) as Map<*, *>
    val project = json["project_info"] as Map<*, *>
    val client = (json["client"] as List<*>).map { it as Map<*, *> }.firstOrNull {
        ((it["client_info"] as Map<*, *>)["android_client_info"] as Map<*, *>)["package_name"] == appId
    } ?: throw GradleException("${file.name} has no Android app $appId.")
    mapOf(
        "google_app_id" to (client["client_info"] as Map<*, *>)["mobilesdk_app_id"].toString(),
        "google_api_key" to ((client["api_key"] as List<*>).first() as Map<*, *>)["current_key"].toString(),
        "gcm_defaultSenderId" to project["project_number"].toString(),
        "project_id" to project["project_id"].toString(),
    )
}

plugins {
    id("com.android.application")
    // The Flutter Gradle Plugin must be applied after the Android and Kotlin Gradle plugins.
    id("dev.flutter.flutter-gradle-plugin")
}

android {
    namespace = "com.shweeain.shweeain_mobile"
    compileSdk = flutter.compileSdkVersion
    // Flutter's NDK unless the machine has another one: -P shweeainNdkVersion=... (see README).
    ndkVersion = providers.gradleProperty("shweeainNdkVersion").getOrElse(flutter.ndkVersion)

    buildFeatures {
        resValues = true
    }

    compileOptions {
        sourceCompatibility = JavaVersion.VERSION_17
        targetCompatibility = JavaVersion.VERSION_17
    }

    defaultConfig {
        // Proposed ID (agreement §1, depends on domain ownership D-02). Each environment can set
        // its own: ./gradlew -PshweeainApplicationId=... or flutter build apk -P... (Phase 22 adds flavours).
        applicationId = providers.gradleProperty("shweeainApplicationId").getOrElse("com.toheain.app")
        // You can update the following values to match your application needs.
        // For more information, see: https://flutter.dev/to/review-gradle-config.
        minSdk = flutter.minSdkVersion
        targetSdk = flutter.targetSdkVersion
        // Uses the version code from pubspec.yaml. When using split APKs, 1000 * ABI_VERSION
        // is added automatically by Flutter. (https://developer.android.com/studio/build/configure-apk-splits#configure-APK-versions)
        // You can force using the value of versionCode by specifying the `-P force-version-code-ignoring-abi=true`
        // flag during build.
        versionCode = flutter.versionCode
        versionName = flutter.versionName
        // Sign-in redirect (flutter_appauth, Phase 12): com.toheain.app:/oauthredirect, as registered for the
        // shweeain-mobile client in the Keycloak realm. Changes together with the realm and AuthConfig.
        manifestPlaceholders["appAuthRedirectScheme"] =
            providers.gradleProperty("shweeainAuthScheme").getOrElse("com.toheain.app")
        // The website whose room links open in the app; must be the host of SHWEEAIN_WEB_BASE_URL. Without it no real
        // link matches (.invalid never exists).
        manifestPlaceholders["appLinkHost"] =
            providers.gradleProperty("shweeainAppLinkHost").getOrElse("website.invalid")
        firebaseSettings.forEach { (name, value) -> resValue("string", name, value) }
    }

    signingConfigs {
        if (keyProperties.containsKey("storeFile")) {
            create("release") {
                storeFile = file(keyProperties.getProperty("storeFile"))
                storePassword = keyProperties.getProperty("storePassword")
                keyAlias = keyProperties.getProperty("keyAlias")
                keyPassword = keyProperties.getProperty("keyPassword")
            }
        }
    }

    buildTypes {
        release {
            signingConfig = signingConfigs.findByName("release")
        }
    }
}

kotlin {
    compilerOptions {
        jvmTarget = org.jetbrains.kotlin.gradle.dsl.JvmTarget.JVM_17
    }
}

flutter {
    source = "../.."
}
