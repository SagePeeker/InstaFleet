package com.instafleet.mobile.data

import android.content.Context
import androidx.security.crypto.EncryptedSharedPreferences
import androidx.security.crypto.MasterKey
import com.instafleet.mobile.model.PersistedFleetState
import kotlinx.serialization.encodeToString
import kotlinx.serialization.json.Json
import java.io.File

/**
 * Lightweight local persistence:
 * - Access tokens stored in Android Keystore-backed EncryptedSharedPreferences.
 * - Fleet state (no plaintext tokens!) written atomically via temp file rename.
 */
class SecureStore(private val context: Context) {

    private val json = Json { ignoreUnknownKeys = true; prettyPrint = false }
    private val stateFile = File(context.filesDir, "instafleet_state.json")
    private val stateTemp = File(context.filesDir, "instafleet_state.json.tmp")

    private val encryptedPrefs by lazy {
        val masterKey = MasterKey.Builder(context)
            .setKeyScheme(MasterKey.KeyScheme.AES256_GCM)
            .build()
        EncryptedSharedPreferences.create(
            context,
            "instafleet_tokens",
            masterKey,
            EncryptedSharedPreferences.PrefKeyEncryptionScheme.AES256_SIV,
            EncryptedSharedPreferences.PrefValueEncryptionScheme.AES256_GCM
        )
    }

    fun saveToken(accountId: String, token: String) {
        if (token.isBlank()) return
        encryptedPrefs.edit().putString("tok_$accountId", token.trim()).apply()
    }

    fun getToken(accountId: String): String =
        encryptedPrefs.getString("tok_$accountId", "") ?: ""

    fun deleteToken(accountId: String) {
        encryptedPrefs.edit().remove("tok_$accountId").apply()
    }

    fun loadState(): PersistedFleetState {
        return try {
            if (!stateFile.exists()) PersistedFleetState()
            else json.decodeFromString(stateFile.readText())
        } catch (_: Exception) {
            PersistedFleetState()
        }
    }

    fun saveState(state: PersistedFleetState) {
        val encoded = json.encodeToString(state)
        stateTemp.writeText(encoded)
        if (!stateTemp.renameTo(stateFile)) {
            stateFile.writeText(encoded)
            stateTemp.delete()
        }
    }
}
