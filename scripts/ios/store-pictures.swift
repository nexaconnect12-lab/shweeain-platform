// Pictures for the App Store screenshots, without Node (see store-screenshots.sh).
//   swift store-pictures.swift rooms <room-pictures.mjs> <folder>        draws the invented rooms
//   swift store-pictures.swift finish <from> <to> <width> <height>       checks the size, removes transparency
import AppKit
import JavaScriptCore

func fail(_ text: String) -> Never {
    FileHandle.standardError.write((text + "\n").data(using: .utf8)!)
    exit(1)
}

func canvas(_ width: Int, _ height: Int, _ draw: (CGContext) -> Void) -> CGImage {
    let context = CGContext(
        data: nil, width: width, height: height, bitsPerComponent: 8, bytesPerRow: 0,
        space: CGColorSpace(name: CGColorSpace.sRGB)!, bitmapInfo: CGImageAlphaInfo.noneSkipLast.rawValue)!
    context.setFillColor(.white)
    context.fill(CGRect(x: 0, y: 0, width: width, height: height))
    context.interpolationQuality = .high
    draw(context)
    return context.makeImage()!
}

func save(_ image: CGImage, _ path: String, _ type: NSBitmapImageRep.FileType, _ options: [NSBitmapImageRep.PropertyKey: Any] = [:]) {
    let data = NSBitmapImageRep(cgImage: image).representation(using: type, properties: options)!
    try! data.write(to: URL(fileURLWithPath: path))
}

let arguments = CommandLine.arguments
switch arguments.dropFirst().first {
case "rooms" where arguments.count == 4:
    // The same drawings as on Google Play: only the part of the script that describes them is used.
    let script = try! String(contentsOfFile: arguments[2], encoding: .utf8)
    guard let start = script.range(of: "const window_"), let end = script.range(of: "await Promise.all") else {
        fail("The room script has changed.")
    }
    let js = JSContext()!
    js.evaluateScript(String(script[start.lowerBound..<end.lowerBound]) + "\nvar result = rooms;")
    guard let rooms = js.objectForKeyedSubscript("result").toArray() as? [String], rooms.count == 5 else {
        fail("Five rooms expected.")
    }
    try! FileManager.default.createDirectory(atPath: arguments[3], withIntermediateDirectories: true)
    for (i, svg) in rooms.enumerated() {
        guard let image = NSImage(data: svg.data(using: .utf8)!) else { fail("Room \(i + 1) cannot be drawn.") }
        let picture = canvas(1000, 750) { context in
            NSGraphicsContext.current = NSGraphicsContext(cgContext: context, flipped: false)
            image.draw(in: NSRect(x: 0, y: 0, width: 1000, height: 750))
        }
        save(picture, "\(arguments[3])/room-\(i + 1).jpg", .jpeg, [.compressionFactor: 0.88])
    }
case "finish" where arguments.count == 6:
    guard let source = NSBitmapImageRep(data: try! Data(contentsOf: URL(fileURLWithPath: arguments[2])))?.cgImage else {
        fail("\(arguments[2]) is no picture.")
    }
    guard source.width == Int(arguments[4]), source.height == Int(arguments[5]) else {
        fail("\(arguments[2]): \(source.width) x \(source.height), expected \(arguments[4]) x \(arguments[5])")
    }
    // Now and then the simulator draws the black camera area, mostly not: the pictures should all look the same.
    let camera = NSBitmapImageRep(cgImage: source).colorAt(x: source.width / 2, y: source.height * 38 / 1000)!
    if max(camera.redComponent, camera.greenComponent, camera.blueComponent) < 0.1 { exit(3) }
    save(canvas(source.width, source.height) { $0.draw(source, in: CGRect(x: 0, y: 0, width: source.width, height: source.height)) },
         arguments[3], .png)
default:
    fail("Usage: see the first lines of this file.")
}
