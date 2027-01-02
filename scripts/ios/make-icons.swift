// Draws the iPhone app icon and the launch picture from the design in apps/mobile/assets/icon/app_icon.svg.
// Run on a Mac from the root of the repository: swift scripts/ios/make-icons.swift
// The shape and colours are repeated here, as in the Android drawables: change all of them together.
import CoreGraphics
import Foundation
import ImageIO
import UniformTypeIdentifiers

let assets = URL(fileURLWithPath: "apps/mobile/ios/Runner/Assets.xcassets")
let srgb = CGColorSpace(name: CGColorSpace.sRGB)!
let green = CGColor(colorSpace: srgb, components: [0x0F / 255, 0x5E / 255, 0x63 / 255, 1])!
let gold = CGColor(colorSpace: srgb, components: [0xF2 / 255, 0xC1 / 255, 0x4E / 255, 1])!

func house() -> CGPath {
  let path = CGMutablePath()
  path.addLines(between: [
    CGPoint(x: 54, y: 30), CGPoint(x: 79, y: 52), CGPoint(x: 75, y: 56.5), CGPoint(x: 72, y: 53.9),
    CGPoint(x: 72, y: 76), CGPoint(x: 36, y: 76), CGPoint(x: 36, y: 53.9), CGPoint(x: 33, y: 56.5),
    CGPoint(x: 29, y: 52),
  ])
  path.closeSubpath()
  path.move(to: CGPoint(x: 48, y: 76))
  path.addLine(to: CGPoint(x: 48, y: 65))
  path.addArc(center: CGPoint(x: 54, y: 65), radius: 6, startAngle: .pi, endAngle: 2 * .pi, clockwise: false)
  path.addLine(to: CGPoint(x: 60, y: 76))
  path.closeSubpath()
  return path
}

/// `box` is the part of the 108 x 108 design that fills the picture. Without a background the picture is transparent;
/// the App Store refuses icons with transparency, so icons have no alpha channel at all.
func draw(_ file: URL, pixels: Int, box: CGRect, background: CGColor?) {
  let alpha: CGImageAlphaInfo = background == nil ? .premultipliedLast : .noneSkipLast
  let context = CGContext(
    data: nil, width: pixels, height: pixels, bitsPerComponent: 8, bytesPerRow: 0, space: srgb,
    bitmapInfo: alpha.rawValue)!
  let size = CGFloat(pixels)
  if let background {
    context.setFillColor(background)
    context.fill(CGRect(x: 0, y: 0, width: size, height: size))
  }
  context.translateBy(x: 0, y: size)
  context.scaleBy(x: size / box.width, y: -size / box.height)
  context.translateBy(x: -box.minX, y: -box.minY)
  context.setFillColor(gold)
  context.addPath(house())
  context.fillPath(using: .evenOdd)

  let target = CGImageDestinationCreateWithURL(file as CFURL, UTType.png.identifier as CFString, 1, nil)!
  CGImageDestinationAddImage(target, context.makeImage()!, nil)
  guard CGImageDestinationFinalize(target) else { fatalError("Cannot write \(file.path)") }
}

struct Contents: Decodable {
  struct Image: Decodable {
    let size: String
    let scale: String
    let filename: String
  }
  let images: [Image]
}

let icons = assets.appendingPathComponent("AppIcon.appiconset")
let contents = try JSONDecoder().decode(
  Contents.self, from: Data(contentsOf: icons.appendingPathComponent("Contents.json")))
for image in contents.images {
  let points = Double(image.size.split(separator: "x")[0])!
  let pixels = Int((points * Double(image.scale.dropLast())!).rounded())
  draw(
    icons.appendingPathComponent(image.filename), pixels: pixels,
    box: CGRect(x: 18, y: 18, width: 72, height: 72), background: green)
}

// 112 points, centred by LaunchScreen.storyboard on the same green.
for scale in 1...3 {
  let name = scale == 1 ? "LaunchImage.png" : "LaunchImage@\(scale)x.png"
  draw(
    assets.appendingPathComponent("LaunchImage.imageset/\(name)"), pixels: 112 * scale,
    box: CGRect(x: 26, y: 25, width: 56, height: 56), background: nil)
}
print("\(contents.images.count) icon entries and 3 launch pictures written")
