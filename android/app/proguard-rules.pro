# Keep kotlinx.serialization descriptors & models intact under R8 minification
-keepattributes *Annotation*, InnerClasses
-dontnote kotlinx.serialization.AnnotationsKt
-keepclassmembers class kotlinx.serialization.json.** {
    *** Companion;
}
-keepclasseswithmembers class com.instafleet.mobile.model.** {
    kotlinx.serialization.KSerializer serializer(...);
}
