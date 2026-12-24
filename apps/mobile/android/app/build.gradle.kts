import java.util.Properties

// Release signing comes only from android/key.properties (git-ignored) or CI secrets, never the debug key.
// Without it a release build stays unsigned and cannot be installed or published (Phase 22: Play App Signing).
val keyProperties = Properties().apply {
    val file = rootProject.file("key.properties")
    if (file.exists()) file.inputStream().use(::load)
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

    compileOptions {
        sourceCompatibility = JavaVersion.VERSION_17
        targetCompatibility = JavaVersion.VERSION_17
    }

    defaultConfig {
        // Proposed ID (agreement §1, depends on domain ownership D-02). Each environment can set
        // its own: ./gradlew -PshweeainApplicationId=... or flutter build apk -P... (Phase 22 adds flavours).
        applicationId = providers.gradleProperty("shweeainApplicationId").getOrElse("com.shweeain.app")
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
        // Sign-in redirect (flutter_appauth, Phase 12): com.shweeain.app:/oauthredirect, as registered for the
        // shweeain-mobile client in the Keycloak realm. Changes together with the realm and AuthConfig.
        manifestPlaceholders["appAuthRedirectScheme"] =
            providers.gradleProperty("shweeainAuthScheme").getOrElse("com.shweeain.app")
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
