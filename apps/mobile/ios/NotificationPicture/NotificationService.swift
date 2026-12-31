import FirebaseMessaging
import UserNotifications

/// Puts the ad's picture into a notification before the iPhone shows it. iOS starts this small program by itself for
/// each push with `mutable-content` (the server sets it only when there is a picture); the app need not run.
/// Google's helper loads the address in `fcm_options.image`. Without a picture the notification arrives as it is.
class NotificationService: UNNotificationServiceExtension {
  /// One of its own: the shared one (`Messaging.serviceExtension()`) remembers only the last of several notifications
  /// that arrive together.
  private let helper = FIRMessagingExtensionHelper()
  private var deliver: ((UNNotificationContent) -> Void)?
  private var content: UNMutableNotificationContent?

  override func didReceive(
    _ request: UNNotificationRequest,
    withContentHandler contentHandler: @escaping (UNNotificationContent) -> Void
  ) {
    guard let content = request.content.mutableCopy() as? UNMutableNotificationContent else {
      contentHandler(request.content)
      return
    }
    deliver = contentHandler
    self.content = content
    helper.populateNotificationContent(content, withContentHandler: contentHandler)
  }

  /// The picture took too long (iOS allows about 30 seconds): the text goes out without it.
  override func serviceExtensionTimeWillExpire() {
    if let deliver, let content { deliver(content) }
  }
}
