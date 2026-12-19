import 'dart:io';

import 'package:flutter_test/flutter_test.dart';

/// Guards the Android and iOS settings from the Phase 04 security review, so a
/// later change or template upgrade cannot silently undo them.
void main() {
  String read(String path) => File(path).readAsStringSync();

  final manifest = read('android/app/src/main/AndroidManifest.xml');

  test('Android: no backup or device transfer of app data (T-40)', () {
    expect(manifest, contains('android:allowBackup="false"'));
    expect(manifest, contains('android:fullBackupContent="false"'));
    expect(manifest, contains('android:dataExtractionRules="@xml/data_extraction_rules"'));
    final rules = read('android/app/src/main/res/xml/data_extraction_rules.xml');
    for (final section in ['cloud-backup', 'device-transfer']) {
      final body = RegExp('<$section>([\\s\\S]*?)</$section>').firstMatch(rules)![1]!;
      for (final domain in ['root', 'file', 'database', 'sharedpref', 'external']) {
        expect(body, contains('<exclude domain="$domain" />'), reason: '$section $domain');
      }
    }
  });

  test('Android: HTTPS only with system certificates', () {
    expect(manifest, contains('android:networkSecurityConfig="@xml/network_security_config"'));
    expect(manifest, isNot(contains('usesCleartextTraffic')));
    final config = read('android/app/src/main/res/xml/network_security_config.xml');
    expect(config, contains('cleartextTrafficPermitted="false"'));
    expect(config, isNot(contains('src="user"')));
  });

  test('Android: release builds may use the network (search needs it)', () {
    expect(manifest, contains('<uses-permission android:name="android.permission.INTERNET"/>'));
  });

  test('Android: plain HTTP only in debug builds, only to the development computer', () {
    final debug = read('android/app/src/debug/res/xml/network_security_config.xml');
    expect(debug, contains('<base-config cleartextTrafficPermitted="false">'));
    final hosts = RegExp(r'<domain[^>]*>([^<]+)</domain>').allMatches(debug).map((m) => m.group(1)).toSet();
    expect(hosts, {'10.0.2.2', 'localhost'});
    expect(debug, isNot(contains('includeSubdomains="true"')));
    expect(read('android/app/src/main/res/xml/network_security_config.xml'), isNot(contains('<domain')));
    expect(Directory('android/app/src/profile/res').existsSync(), isFalse);
  });

  test('Flutter deep linking stays off until verified links exist (T-39)', () {
    expect(manifest, contains('<meta-data android:name="flutter_deeplinking_enabled" android:value="false" />'));
    expect(read('ios/Runner/Info.plist'), matches(RegExp(r'<key>FlutterDeepLinkingEnabled</key>\s*<false/>')));
    // image_picker (Phase 13): iOS refuses photo access without a reason shown to the user.
    expect(read('ios/Runner/Info.plist'), contains('<key>NSPhotoLibraryUsageDescription</key>'));
  });

  test('release builds are never signed with the debug key (T-41)', () {
    final gradle = read('android/app/build.gradle.kts');
    expect(gradle, isNot(contains('getByName("debug")')));
    expect(gradle, contains('signingConfig = signingConfigs.findByName("release")'));
  });

  test("the NDK is Flutter's unless a machine passes another version", () {
    expect(
      read('android/app/build.gradle.kts'),
      contains('ndkVersion = providers.gradleProperty("shweeainNdkVersion").getOrElse(flutter.ndkVersion)'),
    );
  });

  test('the Gradle download is checked against its published checksum', () {
    expect(
      read('android/gradle/wrapper/gradle-wrapper.properties'),
      matches(RegExp(r'distributionSha256Sum=[0-9a-f]{64}')),
    );
  });
}
