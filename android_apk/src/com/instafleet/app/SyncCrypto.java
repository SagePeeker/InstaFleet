package com.instafleet.app;

import android.util.Base64;
import org.json.JSONObject;
import java.nio.charset.StandardCharsets;
import java.security.MessageDigest;
import java.security.SecureRandom;
import java.util.Locale;
import javax.crypto.Cipher;
import javax.crypto.Mac;
import javax.crypto.SecretKeyFactory;
import javax.crypto.spec.GCMParameterSpec;
import javax.crypto.spec.PBEKeySpec;
import javax.crypto.spec.SecretKeySpec;

/**
 * Bit-for-bit compatible with InstaFleet.Core.Services.SyncCrypto (C#):
 * PBKDF2WithHmacSHA256 (100,000 iterations, 16-byte salt, 32-byte key) + AES-256-GCM (12-byte IV, 16-byte tag).
 */
public final class SyncCrypto {
    private static final int PBKDF2_ITERATIONS = 100_000;
    private static final int SALT_BYTES = 16;
    private static final int IV_BYTES = 12;
    private static final int KEY_BITS = 256;
    private static final int TAG_BITS = 128;

    private static final SecureRandom RNG = new SecureRandom();

    private SyncCrypto() {}

    public static String normalizeCode(String syncCode) {
        if (syncCode == null) return "";
        return syncCode.replace("-", "").replace(" ", "").trim().toUpperCase(Locale.US);
    }

    private static byte[] deriveKey(String syncCode, byte[] salt) throws Exception {
        String norm = normalizeCode(syncCode);
        if (norm.length() < 6) throw new IllegalArgumentException("Sync code must be at least 6 characters.");
        PBEKeySpec spec = new PBEKeySpec(norm.toCharArray(), salt, PBKDF2_ITERATIONS, KEY_BITS);
        SecretKeyFactory skf = SecretKeyFactory.getInstance("PBKDF2WithHmacSHA256");
        return skf.generateSecret(spec).getEncoded();
    }

    public static String encryptJson(String plaintextJson, String syncCode) throws Exception {
        byte[] salt = new byte[SALT_BYTES];
        byte[] iv = new byte[IV_BYTES];
        RNG.nextBytes(salt);
        RNG.nextBytes(iv);
        byte[] keyBytes = deriveKey(syncCode, salt);
        Cipher cipher = Cipher.getInstance("AES/GCM/NoPadding");
        cipher.init(Cipher.ENCRYPT_MODE, new SecretKeySpec(keyBytes, "AES"), new GCMParameterSpec(TAG_BITS, iv));
        byte[] combined = cipher.doFinal(plaintextJson.getBytes(StandardCharsets.UTF_8));

        JSONObject env = new JSONObject();
        env.put("format", "instafleet-sync");
        env.put("version", 1);
        env.put("salt", Base64.encodeToString(salt, Base64.NO_WRAP));
        env.put("iv", Base64.encodeToString(iv, Base64.NO_WRAP));
        env.put("ciphertext", Base64.encodeToString(combined, Base64.NO_WRAP));
        env.put("timestamp", System.currentTimeMillis() / 1000L);
        return env.toString();
    }

    public static String decryptJson(String envelopeJson, String syncCode) throws Exception {
        JSONObject env = new JSONObject(envelopeJson);
        if (!"instafleet-sync".equals(env.optString("format"))) {
            throw new IllegalArgumentException("Unrecognized sync file format.");
        }
        byte[] salt = Base64.decode(env.getString("salt"), Base64.NO_WRAP);
        byte[] iv = Base64.decode(env.getString("iv"), Base64.NO_WRAP);
        byte[] combined = Base64.decode(env.getString("ciphertext"), Base64.NO_WRAP);
        byte[] keyBytes = deriveKey(syncCode, salt);
        Cipher cipher = Cipher.getInstance("AES/GCM/NoPadding");
        cipher.init(Cipher.DECRYPT_MODE, new SecretKeySpec(keyBytes, "AES"), new GCMParameterSpec(TAG_BITS, iv));
        byte[] plain = cipher.doFinal(combined);
        return new String(plain, StandardCharsets.UTF_8);
    }

    public static String computeHmacHex(String syncCode, String timestampStr, byte[] rawBody) throws Exception {
        MessageDigest sha = MessageDigest.getInstance("SHA-256");
        String bodyHash = toHex(sha.digest(rawBody));
        String msg = timestampStr + ":" + bodyHash;
        Mac mac = Mac.getInstance("HmacSHA256");
        mac.init(new SecretKeySpec(normalizeCode(syncCode).getBytes(StandardCharsets.UTF_8), "HmacSHA256"));
        return toHex(mac.doFinal(msg.getBytes(StandardCharsets.UTF_8)));
    }

    private static String toHex(byte[] bytes) {
        StringBuilder sb = new StringBuilder(bytes.length * 2);
        for (byte b : bytes) sb.append(String.format(Locale.US, "%02x", b & 0xff));
        return sb.toString();
    }
}
