import Flutter
import Testing
import UIKit
import UserNotifications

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

  /// What the extension makes of a push with this picture address.
  private func delivered(image: String?, title: String = "Bright common room") async -> UNNotificationContent {
    let content = UNMutableNotificationContent()
    content.title = title
    content.body = "Is the room still available?"
    if let image { content.userInfo = ["fcm_options": ["image": image]] }
    let request = UNNotificationRequest(identifier: "test", content: content, trigger: nil)
    let service = NotificationService()
    return await withCheckedContinuation { done in
      service.didReceive(request) { done.resume(returning: $0) }
    }
  }

  @Test func aNotificationShowsTheAdsPicture() async throws {
    let picture = FileManager.default.temporaryDirectory.appendingPathComponent("medium.jpg")
    let drawn = UIGraphicsImageRenderer(size: CGSize(width: 40, height: 30)).image { $0.fill(CGRect(x: 0, y: 0, width: 40, height: 30)) }
    try #require(drawn.jpegData(compressionQuality: 0.8)).write(to: picture)

    let shown = await delivered(image: picture.absoluteString)
    #expect(shown.attachments.count == 1)
    #expect(shown.attachments.first?.type == "public.jpeg")
    #expect(shown.body == "Is the room still available?")
  }

  @Test func aNotificationArrivesWithoutAPicture() async {
    for image in [nil, "", "file:///not/there.jpg"] {
      let shown = await delivered(image: image)
      #expect(shown.attachments.isEmpty)
      #expect(shown.title == "Bright common room")
    }
  }

  @Test func notificationsThatArriveTogetherStayApart() async {
    let titles = (1...8).map { "Room \($0)" }
    let shown = await withTaskGroup(of: (String, String).self) { group in
      for title in titles {
        group.addTask { (title, await self.delivered(image: "file:///not/there.jpg", title: title).title) }
      }
      return await group.reduce(into: [:]) { $0[$1.0] = $1.1 }
    }
    for title in titles { #expect(shown[title] == title) }
  }
}
