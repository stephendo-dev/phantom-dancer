#!/bin/bash
set -euo pipefail

# Script to create a macOS .app bundle from the published binary

APP_NAME="Phantom Dancer"
BUNDLE_NAME="${APP_NAME}.app"
EXECUTABLE_NAME="PhantomDancer"
MAC_ARCH="x64"
if [[ "$(uname -m)" == "arm64" ]]; then
    MAC_ARCH="arm64"
fi
PUBLISH_DIR="${1:-./Phantom/bin/Release/net10.0/osx-${MAC_ARCH}/publish}"
OUTPUT_DIR="${2:-./dist}"
BUNDLE_DIR="${OUTPUT_DIR}/${BUNDLE_NAME}"
SCRIPT_DIR="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)"

if [[ ! -x "${PUBLISH_DIR}/${EXECUTABLE_NAME}" ]]; then
    echo "Publish the self-contained macOS executable before creating the app bundle." >&2
    exit 1
fi

echo "Creating macOS app bundle: ${BUNDLE_NAME}"

# Create the bundle structure
mkdir -p "${BUNDLE_DIR}/Contents/MacOS" "${BUNDLE_DIR}/Contents/Resources"

# Copy the executable
cp "${PUBLISH_DIR}/${EXECUTABLE_NAME}" "${BUNDLE_DIR}/Contents/MacOS/"

cp "${SCRIPT_DIR}/../Phantom/Resources/PhantomDancer.icns" "${BUNDLE_DIR}/Contents/Resources/"

# Create Info.plist
cat > "${BUNDLE_DIR}/Contents/Info.plist" << EOF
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
    <string>12.0</string>
    <key>NSHighResolutionCapable</key>
    <true/>
    <key>LSUIElement</key>
    <true/>
    <key>NSHumanReadableCopyright</key>
    <string>Phantom Dancer. Based on Deceive (GNU GPL v3).</string>
</dict>
</plist>
EOF

# Seal the entire local bundle, including its metadata and resources.
codesign --force --sign - "${BUNDLE_DIR}"
codesign --verify --deep --strict "${BUNDLE_DIR}"

echo "✅ macOS app bundle created at: ${OUTPUT_DIR}/${BUNDLE_NAME}"
echo ""
echo "To create a DMG installer, run:"
echo "  hdiutil create -volname \"${APP_NAME}\" -srcfolder \"${OUTPUT_DIR}/${BUNDLE_NAME}\" -ov -format UDZO \"${OUTPUT_DIR}/${APP_NAME}.dmg\""
