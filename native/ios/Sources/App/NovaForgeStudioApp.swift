import SwiftUI

@main
@MainActor
struct NovaForgeStudioApp: App {
    @StateObject private var session = AccountSession()

    var body: some Scene {
        WindowGroup {
            Group {
                if session.restoring {
                    ProgressView("正在校验云端会话…")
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
