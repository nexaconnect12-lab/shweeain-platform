import Flutter
import UIKit

@main
@objc class AppDelegate: FlutterAppDelegate, FlutterImplicitEngineDelegate {
  override func application(
    _ application: UIApplication,
    didFinishLaunchingWithOptions launchOptions: [UIApplication.LaunchOptionsKey: Any]?
  ) -> Bool {
    return super.application(application, didFinishLaunchingWithOptions: launchOptions)
  }

  func didInitializeImplicitFlutterEngine(_ engineBridge: FlutterImplicitEngineBridge) {
    GeneratedPluginRegistrant.register(with: engineBridge.pluginRegistry)
    guard let registrar = engineBridge.pluginRegistry.registrar(forPlugin: "ShweEainPhone") else { return }
    SceneDelegate.registerLinks(registrar.messenger())
    // Our page in the phone's settings (lib/features/notifications/data/push_registrar.dart).
    FlutterMethodChannel(name: "shweeain/notifications", binaryMessenger: registrar.messenger())
      .setMethodCallHandler { call, result in
        switch call.method {
        case "openSettings":
          if #available(iOS 16.0, *) {
            AppDelegate.open(UIApplication.openNotificationSettingsURLString, result)
          } else {
            AppDelegate.open(UIApplication.openSettingsURLString, result)
          }
        case "openAppSettings":
          AppDelegate.open(UIApplication.openSettingsURLString, result)
        default:
          result(FlutterMethodNotImplemented)
        }
      }
    // The installed version (lib/core/app_info/app_version.dart). "openStore" follows with the App Store page.
    FlutterMethodChannel(name: "shweeain/app_info", binaryMessenger: registrar.messenger())
      .setMethodCallHandler { call, result in
        guard call.method == "version" else { return result(FlutterMethodNotImplemented) }
        let info = Bundle.main.infoDictionary
        guard let version = info?["CFBundleShortVersionString"] as? String,
          let build = info?["CFBundleVersion"] as? String
        else { return result(nil) }
        result("\(version) (\(build))")
      }
    // Opens a page of our website in the browser, or a chat link in WhatsApp (lib/core/share/web_page.dart).
    FlutterMethodChannel(name: "shweeain/web_page", binaryMessenger: registrar.messenger())
      .setMethodCallHandler { call, result in
        guard call.method == "open" else { return result(FlutterMethodNotImplemented) }
        let page = call.arguments as? String ?? ""
        // Web addresses only: nothing else may start another app from here.
        guard ["https", "http"].contains(URL(string: page)?.scheme?.lowercased()) else { return result(false) }
        AppDelegate.open(page, result)
      }
  }

  /// Answers false when the phone cannot open it.
  private static func open(_ address: String, _ result: @escaping FlutterResult) {
    guard let url = URL(string: address) else { return result(false) }
    UIApplication.shared.open(url) { result($0) }
  }
}
