#!/bin/bash
set -e

# Script to build Phantom Dancer for all platforms

echo "🚀 Building Phantom Dancer for all platforms..."
echo ""

# Clean previous builds
echo "🧹 Cleaning previous builds..."
dotnet clean
rm -rf dist/

# Detect macOS architecture
if [[ $(uname) == "Darwin" ]]; then
    if [[ $(uname -m) == "arm64" ]]; then
        MAC_ARCH="osx-arm64"
        echo "📱 Detected Apple Silicon (ARM64)"
    else
        MAC_ARCH="osx-x64"
        echo "💻 Detected Intel Mac (x64)"
    fi
else
    MAC_ARCH="osx-x64"
fi

# Build for macOS
echo ""
echo "🍎 Building for macOS (${MAC_ARCH})..."
dotnet publish -c Release -r ${MAC_ARCH} --self-contained true -p:PublishSingleFile=true
echo "✅ macOS build complete"

# Build for Windows
echo ""
echo "🪟 Building for Windows (win-x64)..."
dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true
echo "✅ Windows build complete"

# Build for Linux
echo ""
echo "🐧 Building for Linux (linux-x64)..."
dotnet publish -c Release -r linux-x64 --self-contained true -p:PublishSingleFile=true
echo "✅ Linux build complete"

# Create macOS app bundle
echo ""
echo "📦 Creating macOS app bundle..."
PUBLISH_DIR="./Phantom/bin/Release/net10.0/${MAC_ARCH}/publish"
EXECUTABLE_NAME="PhantomDancer"
APP_NAME="Phantom Dancer"
BUNDLE_NAME="${APP_NAME}.app"
OUTPUT_DIR="./dist"

mkdir -p "${OUTPUT_DIR}/${BUNDLE_NAME}/Contents/MacOS"
mkdir -p "${OUTPUT_DIR}/${BUNDLE_NAME}/Contents/Resources"
cp -r "${PUBLISH_DIR}"/* "${OUTPUT_DIR}/${BUNDLE_NAME}/Contents/MacOS/"

if [ -f "./Phantom/Resources/PhantomDancer.icns" ]; then
    cp "./Phantom/Resources/PhantomDancer.icns" "${OUTPUT_DIR}/${BUNDLE_NAME}/Contents/Resources/PhantomDancer.icns"
fi

cat > "${OUTPUT_DIR}/${BUNDLE_NAME}/Contents/Info.plist" << EOF
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
    <key>CFBundleDevelopmentRegion</key>
    <string>en</string>
    <key>CFBundleExecutable</key>
    <string>${EXECUTABLE_NAME}</string>
    <key>CFBundleIconFile</key>
    <string>PhantomDancer</string>
    <key>CFBundleIdentifier</key>
    <string>com.phantomdancer.app</string>
    <key>CFBundleInfoDictionaryVersion</key>
    <string>6.0</string>
    <key>CFBundleName</key>
    <string>${APP_NAME}</string>
    <key>CFBundlePackageType</key>
    <string>APPL</string>
    <key>CFBundleShortVersionString</key>
    <string>1.0.0</string>
    <key>CFBundleVersion</key>
    <string>1.0.0</string>
    <key>LSMinimumSystemVersion</key>
    <string>10.15</string>
    <key>NSHighResolutionCapable</key>
    <true/>
    <key>LSUIElement</key>
    <true/>
    <key>NSHumanReadableCopyright</key>
    <string>Phantom Dancer. Based on Deceive (GNU GPL v3).</string>
</dict>
</plist>
EOF

chmod +x "${OUTPUT_DIR}/${BUNDLE_NAME}/Contents/MacOS/${EXECUTABLE_NAME}"
echo "✅ macOS app bundle created at: ${OUTPUT_DIR}/${BUNDLE_NAME}"

echo ""
echo "✨ All builds complete!"
echo ""
echo "Build artifacts:"
echo "  - macOS: ./dist/${BUNDLE_NAME}"
echo "  - Windows: ./Phantom/bin/Release/net10.0/win-x64/publish/PhantomDancer.exe"
echo "  - Linux: ./Phantom/bin/Release/net10.0/linux-x64/publish/PhantomDancer"
echo ""
echo "To create a macOS DMG:"
echo "  hdiutil create -volname \"Phantom Dancer\" -srcfolder \"./dist/${BUNDLE_NAME}\" -ov -format UDZO \"./dist/PhantomDancer.dmg\""
