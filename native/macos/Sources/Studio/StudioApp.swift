import AppKit
import SwiftUI
import Shared

@main
@MainActor
struct StudioApp: App {
    @StateObject private var session = AccountSession()

    init() {
        NSApplication.shared.setActivationPolicy(.regular)
        NSApplication.shared.activate(ignoringOtherApps: true)
    }

    var body: some Scene {
        WindowGroup("NovaForge Studio") {
            Group {
                if session.restoring {
                    ProgressView("正在校验云端会话…")
                        .frame(minWidth: 520, minHeight: 520)
                } else if let account = session.account {
                    HomeView(account: account, onSignOut: { session.signOut() })
                } else {
                    LoginView(client: session.client, initialEmail: session.lastEmail) { account in
                        session.signIn(account)
                    }
                }
            }
            .task { await session.restore() }
        }
    }
}
