#!/bin/bash
set -e

# Script to create a macOS .app bundle from the published binary

APP_NAME="Phantom Dancer"
BUNDLE_NAME="${APP_NAME}.app"
PUBLISH_DIR="./Phantom/bin/Release/net9.0/osx-x64/publish"
OUTPUT_DIR="./dist"

echo "Creating macOS app bundle: ${BUNDLE_NAME}"

# Create the bundle structure
mkdir -p "${OUTPUT_DIR}/${BUNDLE_NAME}/Contents/MacOS"
mkdir -p "${OUTPUT_DIR}/${BUNDLE_NAME}/Contents/Resources"

# Copy the executable
cp -r "${PUBLISH_DIR}"/* "${OUTPUT_DIR}/${BUNDLE_NAME}/Contents/MacOS/"

# Copy the icon (convert from .ico to .icns if needed)
if [ -f "./Phantom/Resources/deceive.ico" ]; then
    cp "./Phantom/Resources/deceive.ico" "${OUTPUT_DIR}/${BUNDLE_NAME}/Contents/Resources/deceive.ico"
fi

# Create Info.plist
cat > "${OUTPUT_DIR}/${BUNDLE_NAME}/Contents/Info.plist" << EOF
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
    <key>CFBundleDevelopmentRegion</key>
    <string>en</string>
    <key>CFBundleExecutable</key>
    <string>${APP_NAME}</string>
    <key>CFBundleIconFile</key>
    <string>deceive.ico</string>
    <key>CFBundleIdentifier</key>
    <string>com.molenzwiebel.deceive</string>
    <key>CFBundleInfoDictionaryVersion</key>
    <string>6.0</string>
    <key>CFBundleName</key>
    <string>${APP_NAME}</string>
    <key>CFBundlePackageType</key>
    <string>APPL</string>
    <key>CFBundleShortVersionString</key>
    <string>1.17.2</string>
    <key>CFBundleVersion</key>
    <string>1.17.2.0</string>
    <key>LSMinimumSystemVersion</key>
    <string>10.15</string>
    <key>NSHighResolutionCapable</key>
    <true/>
    <key>NSHumanReadableCopyright</key>
    <string>Copyright © 2024 Molenzwiebel. Licensed under GNU GPL v3.</string>
</dict>
</plist>
EOF

# Make the executable... executable
chmod +x "${OUTPUT_DIR}/${BUNDLE_NAME}/Contents/MacOS/${APP_NAME}"

echo "✅ macOS app bundle created at: ${OUTPUT_DIR}/${BUNDLE_NAME}"
echo ""
echo "To create a DMG installer, run:"
echo "  hdiutil create -volname \"${APP_NAME}\" -srcfolder \"${OUTPUT_DIR}/${BUNDLE_NAME}\" -ov -format UDZO \"${OUTPUT_DIR}/${APP_NAME}.dmg\""
