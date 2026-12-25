# PhoneB ProGuard / R8 rules
-keep class com.phoneb.app.** { *; }

-keep class com.journeyapps.barcodescanner.** { *; }
-keep class com.google.zxing.** { *; }

-keep class androidx.security.crypto.** { *; }
-keep class com.google.crypto.tink.** { *; }
-dontwarn com.google.crypto.tink.**
-dontwarn com.google.errorprone.annotations.**
-dontwarn javax.annotation.**
-dontwarn org.conscrypt.**
-dontwarn org.bouncycastle.**
-dontwarn org.openjsse.**
-dontwarn okhttp3.**
-dontwarn okio.**
