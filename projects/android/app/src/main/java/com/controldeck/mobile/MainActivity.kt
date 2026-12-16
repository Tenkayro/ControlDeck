package com.controldeck.mobile

import android.os.Bundle
import android.view.WindowManager
import androidx.activity.ComponentActivity
import androidx.activity.compose.setContent
import androidx.activity.enableEdgeToEdge
import androidx.activity.result.contract.ActivityResultContracts
import androidx.core.view.WindowCompat
import androidx.core.view.WindowInsetsCompat
import androidx.core.view.WindowInsetsControllerCompat
import androidx.lifecycle.ViewModelProvider
import com.controldeck.mobile.deck.DeckScreen
import com.controldeck.mobile.localization.Strings
import com.controldeck.mobile.localization.tr
import com.controldeck.mobile.network.DeckConnection
import com.journeyapps.barcodescanner.ScanContract
import com.journeyapps.barcodescanner.ScanOptions

class MainActivity : ComponentActivity() {
    private val deck by lazy { ViewModelProvider(this)[DeckConnection::class.java] }
    private val scanner = registerForActivityResult(ScanContract()) { result ->
        result.contents?.let(deck::pair)
    }
    private val camera = registerForActivityResult(ActivityResultContracts.RequestPermission()) { allowed ->
        if (allowed) launchScanner() else deck.cameraDenied()
    }

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        Strings.initialize(this)
        enableEdgeToEdge()
        immersive()
        setContent {
            DeckScreen(
                connection = deck,
                scan = { camera.launch(android.Manifest.permission.CAMERA) },
                keepAwake = { enabled ->
                    if (enabled) window.addFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON)
                    else window.clearFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON)
                },
            )
        }
    }

    override fun onStart() {
        super.onStart()
        deck.start()
    }

    override fun onStop() {
        deck.stop()
        super.onStop()
    }

    override fun onWindowFocusChanged(hasFocus: Boolean) {
        super.onWindowFocusChanged(hasFocus)
        if (hasFocus) immersive()
    }

    private fun immersive() {
        WindowCompat.getInsetsController(window, window.decorView).apply {
            systemBarsBehavior = WindowInsetsControllerCompat.BEHAVIOR_SHOW_TRANSIENT_BARS_BY_SWIPE
            hide(WindowInsetsCompat.Type.systemBars())
        }
    }

    private fun launchScanner() {
        scanner.launch(ScanOptions().setDesiredBarcodeFormats(ScanOptions.QR_CODE)
            .setPrompt(tr("devices.scanPrompt"))
            .setBeepEnabled(false).setOrientationLocked(true))
    }
}
