#!/usr/bin/env python3
"""Adjusts the Android project `flutter create` makes (CI creates it fresh each run).

  python3 tool/patch_native.py android

- App name "IronHawk", minSdk 24.
- Camera (QR codes) and biometrics only. INTERNET is removed, even if a library asks for it: IronHawk is local only.
- No phone backups of the app's data (the accounts' key lives in the Android Keystore, which backups don't carry).
- MainActivity: a FragmentActivity (fingerprint/face prompt), FLAG_SECURE (no screenshots, screen recordings or
  recent-apps previews), and the "ironhawk/clipboard" channel that copies codes marked as sensitive.
"""
import glob
import re
import sys


def read(p):
    with open(p, encoding="utf-8") as f:
        return f.read()


def write(p, s):
    with open(p, "w", encoding="utf-8") as f:
        f.write(s)
    print("patched", p)


def android():
    m = "android/app/src/main/AndroidManifest.xml"
    s = read(m)
    s = s.replace('android:label="ironhawk"', 'android:label="IronHawk"')
    if "xmlns:tools" not in s:
        s = s.replace('<manifest xmlns:android="http://schemas.android.com/apk/res/android"',
                      '<manifest xmlns:android="http://schemas.android.com/apk/res/android"\n    xmlns:tools="http://schemas.android.com/tools"', 1)
    perms = [
        '<uses-permission android:name="android.permission.CAMERA"/>',
        '<uses-permission android:name="android.permission.USE_BIOMETRIC"/>',
        '<uses-feature android:name="android.hardware.camera" android:required="false"/>',
        '<uses-permission android:name="android.permission.INTERNET" tools:node="remove"/>',
        '<uses-permission android:name="android.permission.ACCESS_NETWORK_STATE" tools:node="remove"/>',
    ]
    for p in perms:
        if p not in s:
            s = s.replace("<application", f"{p}\n    <application", 1)
    if "allowBackup" not in s:
        s = s.replace("<application", '<application android:allowBackup="false" android:fullBackupContent="false" android:dataExtractionRules="@xml/data_extraction_rules"', 1)
    write(m, s)

    import os
    os.makedirs("android/app/src/main/res/xml", exist_ok=True)
    write("android/app/src/main/res/xml/data_extraction_rules.xml", """<?xml version="1.0" encoding="utf-8"?>
<data-extraction-rules>
    <cloud-backup><exclude domain="root" /><exclude domain="file" /><exclude domain="database" /><exclude domain="sharedpref" /><exclude domain="external" /></cloud-backup>
    <device-transfer><exclude domain="root" /><exclude domain="file" /><exclude domain="database" /><exclude domain="sharedpref" /><exclude domain="external" /></device-transfer>
</data-extraction-rules>
""")

    g = "android/app/build.gradle.kts"
    s = read(g)
    s = re.sub(r"minSdk\s*=\s*flutter\.minSdkVersion", "minSdk = 24", s)
    write(g, s)

    for p in glob.glob("android/app/src/main/kotlin/**/MainActivity.kt", recursive=True):
        package = re.search(r"^package\s+([\w.]+)", read(p), re.M).group(1)
        write(p, f"""package {package}

import android.content.ClipData
import android.content.ClipDescription
import android.content.ClipboardManager
import android.content.Context
import android.os.Build
import android.os.Bundle
import android.os.PersistableBundle
import android.view.WindowManager
import io.flutter.embedding.android.FlutterFragmentActivity
import io.flutter.embedding.engine.FlutterEngine
import io.flutter.plugin.common.MethodChannel

class MainActivity : FlutterFragmentActivity() {{
    override fun onCreate(savedInstanceState: Bundle?) {{
        super.onCreate(savedInstanceState)
        window.setFlags(WindowManager.LayoutParams.FLAG_SECURE, WindowManager.LayoutParams.FLAG_SECURE)
    }}

    override fun configureFlutterEngine(flutterEngine: FlutterEngine) {{
        super.configureFlutterEngine(flutterEngine)
        MethodChannel(flutterEngine.dartExecutor.binaryMessenger, "ironhawk/clipboard").setMethodCallHandler {{ call, result ->
            val cm = getSystemService(Context.CLIPBOARD_SERVICE) as ClipboardManager
            when (call.method) {{
                "copy" -> {{
                    val clip = ClipData.newPlainText("IronHawk code", call.argument<String>("text") ?: "")
                    if (Build.VERSION.SDK_INT >= 24) {{
                        clip.description.extras = PersistableBundle().apply {{
                            putBoolean(if (Build.VERSION.SDK_INT >= 33) ClipDescription.EXTRA_IS_SENSITIVE else "android.content.extra.IS_SENSITIVE", true)
                        }}
                    }}
                    cm.setPrimaryClip(clip)
                    result.success(true)
                }}
                "clear" -> {{
                    if (Build.VERSION.SDK_INT >= 28) cm.clearPrimaryClip() else cm.setPrimaryClip(ClipData.newPlainText("", ""))
                    result.success(true)
                }}
                else -> result.notImplemented()
            }}
        }}
    }}
}}
""")


if __name__ == "__main__":
    {"android": android}[sys.argv[1]]()
