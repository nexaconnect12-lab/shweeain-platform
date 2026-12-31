import Flutter
import Testing
import UIKit

@testable import Runner

/// Stands in for the app's Dart side.
private final class FakeMessenger: NSObject, FlutterBinaryMessenger {
  private let codec = FlutterStandardMethodCodec.sharedInstance()
  private var handler: FlutterBinaryMessageHandler?
  private(set) var sent: [String] = []

  func send(onChannel channel: String, message: Data?) {
    if let message { sent.append(codec.decodeMethodCall(message).method) }
  }

  func send(onChannel channel: String, message: Data?, binaryReply callback: FlutterBinaryReply?) {
    send(onChannel: channel, message: message)
  }

  func setMessageHandlerOnChannel(
    _ channel: String, binaryMessageHandler handler: FlutterBinaryMessageHandler?
  ) -> FlutterBinaryMessengerConnection {
    self.handler = handler
    return 1
  }

  func cleanUpConnection(_ connection: FlutterBinaryMessengerConnection) {}

  func take() -> String? {
    var answer: String?
    handler?(codec.encode(FlutterMethodCall(methodName: "take", arguments: nil))) { reply in
      if let reply { answer = self.codec.decodeEnvelope(reply) as? String }
    }
    return answer
  }
}

@MainActor
struct RunnerTests {
  @Test func aWebsiteLinkReachesTheAppOnce() throws {
    let messenger = FakeMessenger()
    SceneDelegate.registerLinks(messenger)
    let scene = try #require(UIApplication.shared.connectedScenes.first)
    let page = "https://toheain.com/en/listings/00000000-0000-0000-0000-000000000001"

    let other = NSUserActivity(activityType: "com.toheain.app.other")
    other.webpageURL = URL(string: page)
    SceneDelegate().scene(scene, continue: other)
    #expect(messenger.take() == nil)

    let link = NSUserActivity(activityType: NSUserActivityTypeBrowsingWeb)
    link.webpageURL = URL(string: page)
    SceneDelegate().scene(scene, continue: link)
    #expect(messenger.sent == ["arrived"])
    #expect(messenger.take() == page)
    #expect(messenger.take() == nil)
  }
}
