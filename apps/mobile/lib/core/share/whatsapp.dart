/// A link that opens a WhatsApp chat with [number] (E.164, with or without `+`) and [text] ready to send. Without
/// WhatsApp on the device it opens WhatsApp's own web page.
Uri whatsAppLink(String number, String text) =>
    Uri.parse('https://wa.me/${number.replaceAll(RegExp('[^0-9]'), '')}?text=${Uri.encodeComponent(text)}');
