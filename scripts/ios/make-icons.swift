// Draws the iPhone app icon and the launch picture: two homes together, the gold one behind the cream one.
// Run on a Mac from the root of the repository: swift scripts/ios/make-icons.swift
// The design is 1024 x 1024. Android, the website and the stores have their own copies: change all of them together.
import CoreGraphics
import Foundation
import ImageIO
import UniformTypeIdentifiers

let assets = URL(fileURLWithPath: "apps/mobile/ios/Runner/Assets.xcassets")
let srgb = CGColorSpace(name: CGColorSpace.sRGB)!

func colour(_ hex: Int) -> CGColor {
  let parts = [hex >> 16, hex >> 8, hex].map { CGFloat($0 & 0xFF) / 255 }
  return CGColor(colorSpace: srgb, components: parts + [1])!
}

let gold = colour(0xF2C14E)
let cream = colour(0xFFF6E0)
let background = CGGradient(colorsSpace: srgb, colors: [colour(0x14757B), colour(0x0A4549)] as CFArray, locations: nil)!
let line: CGFloat = 100
let gap: CGFloat = 26

/// A home as the middle of its thick line: the top of the roof, half the width, the heights of roof and walls.
func home(x: CGFloat, y: CGFloat, half: CGFloat, roof: CGFloat, wall: CGFloat) -> CGPath {
  let path = CGMutablePath()
  path.addLines(between: [
    CGPoint(x: x, y: y), CGPoint(x: x + half, y: y + roof), CGPoint(x: x + half, y: y + roof + wall),
    CGPoint(x: x - half, y: y + roof + wall), CGPoint(x: x - half, y: y + roof),
  ])
  path.closeSubpath()
  return path
}

func drawHomes(_ context: CGContext) {
  let front = home(x: 606, y: 372, half: 200, roof: 160, wall: 270)
  context.setLineJoin(.round)
  // In a layer of its own, so that the gap shows what is behind the homes.
  context.beginTransparencyLayer(auxiliaryInfo: nil)
  context.setStrokeColor(gold)
  context.setLineWidth(line)
  context.addPath(home(x: 412, y: 216, half: 196, roof: 156, wall: 250))
  context.strokePath()
  context.setBlendMode(.clear)
  context.setLineWidth(line + 2 * gap)
  context.addPath(front)
  context.drawPath(using: .fillStroke)
  context.setBlendMode(.normal)
  context.setStrokeColor(cream)
  context.setLineWidth(line)
  context.addPath(front)
  context.strokePath()
  context.endTransparencyLayer()
}

/// `box` is the part of the design that fills the picture. Without a background the picture is transparent;
/// the App Store refuses icons with transparency, so icons have no alpha channel at all.
func draw(_ file: URL, pixels: Int, box: CGRect, filled: Bool) {
  let alpha: CGImageAlphaInfo = filled ? .noneSkipLast : .premultipliedLast
  let context = CGContext(
    data: nil, width: pixels, height: pixels, bitsPerComponent: 8, bytesPerRow: 0, space: srgb,
    bitmapInfo: alpha.rawValue)!
  let size = CGFloat(pixels)
  context.translateBy(x: 0, y: size)
  context.scaleBy(x: size / box.width, y: -size / box.height)
  context.translateBy(x: -box.minX, y: -box.minY)
  if filled {
    context.drawLinearGradient(
      background, start: CGPoint(x: 0, y: box.minY), end: CGPoint(x: 0, y: box.maxY), options: [])
  }
  drawHomes(context)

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
    box: CGRect(x: 0, y: 0, width: 1024, height: 1024), filled: true)
}

// 112 points, centred by LaunchScreen.storyboard on the brand green.
for scale in 1...3 {
  let name = scale == 1 ? "LaunchImage.png" : "LaunchImage@\(scale)x.png"
  draw(
    assets.appendingPathComponent("LaunchImage.imageset/\(name)"), pixels: 112 * scale,
    box: CGRect(x: 126, y: 124, width: 770, height: 770), filled: false)
}
print("\(contents.images.count) icon entries and 3 launch pictures written")
