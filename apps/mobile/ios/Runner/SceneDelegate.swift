import Flutter
import UIKit

/// Takes links to our website that iOS opens with the app (universal links) and keeps the last one until the app asks
/// for it (lib/core/routing/link_source.dart). What a link may open is decided in lib/core/routing/app_links.dart.
class SceneDelegate: FlutterSceneDelegate {
  private static var link: String?
  private static var links: FlutterMethodChannel?

  static func registerLinks(_ messenger: FlutterBinaryMessenger) {
    links = FlutterMethodChannel(name: "shweeain/links", binaryMessenger: messenger)
    links?.setMethodCallHandler { call, result in
      guard call.method == "take" else { return result(FlutterMethodNotImplemented) }
      result(link)
      link = nil
    }
  }

  // The link that starts the app.
  override func scene(
    _ scene: UIScene, willConnectTo session: UISceneSession, options connectionOptions: UIScene.ConnectionOptions
  ) {
    connectionOptions.userActivities.forEach(SceneDelegate.keep)
    super.scene(scene, willConnectTo: session, options: connectionOptions)
  }

  // A link while the app is running.
  override func scene(_ scene: UIScene, continue userActivity: NSUserActivity) {
    SceneDelegate.keep(userActivity)
    super.scene(scene, continue: userActivity)
  }

  private static func keep(_ activity: NSUserActivity) {
    guard activity.activityType == NSUserActivityTypeBrowsingWeb, let page = activity.webpageURL else { return }
    link = page.absoluteString
    links?.invokeMethod("arrived", arguments: nil)
  }
}
