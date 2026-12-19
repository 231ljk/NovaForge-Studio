import Combine
import Foundation

/// 统一云账号入口：CloudBase 云函数 login 的 HTTP 地址，五端与小程序共用同一账号库。
public let cloudEndpoint = URL(string: "https://very-squid-d5gwcdki10d56d962-1454056908.ap-shanghai.app.tcloudbase.com/login")!

public struct NfAccount: Codable, Identifiable, Equatable {
    public var id: String
    public var email: String
    public var name: String
    public var homeName: String
    public var seed: Int
    public var admin: Bool
    public var roles: [String]
    public var roleLabels: [String]
    public var isRoot: Bool
    public var builtin: Bool
    public var token: String
    public var tokenTs: Double

    public var displayName: String { name.isEmpty ? email : name }

    public var hasValidToken: Bool {
        guard !token.isEmpty, tokenTs > 0 else { return false }
        let nowMs = Date().timeIntervalSince1970 * 1000
        return nowMs - tokenTs < 30 * 24 * 60 * 60 * 1000
    }
}

/// 认证结果：needsCreate 表示邮箱尚未注册，可确认后创建。
public struct AuthOutcome {
    public var ok: Bool
    public var account: NfAccount?
    public var code: String
    public var message: String
    public var needsCreate: Bool
    public var networkError: Bool
}

func isValidEmail(_ email: String) -> Bool {
    let pattern = "^[A-Za-z0-9._%+-]+@[A-Za-z0-9.-]+[.][A-Za-z]{2,}$"
    return email.range(of: pattern, options: .regularExpression) != nil
}

struct CloudReply: Decodable {
    struct Payload: Decodable { let account: NfAccount? }
    struct Failure: Decodable { let code: String?; let message: String? }
    let ok: Bool?
    let code: String?
    let message: String?
    let payload: Payload?
    let error: Failure?

    enum CodingKeys: String, CodingKey {
        case ok, code, message, error
        case payload = "data"
    }
}

/// 云端账号客户端：密码只在云端校验，本机仅缓存会话 token。
public final class CloudAccountClient {
    public init() {}

    private func post(_ body: [String: Any]) async throws -> CloudReply {
        var request = URLRequest(url: cloudEndpoint)
        request.httpMethod = "POST"
        request.setValue("application/json", forHTTPHeaderField: "Content-Type")
        request.httpBody = try JSONSerialization.data(withJSONObject: body)
        request.timeoutInterval = 25
        let (data, _) = try await URLSession.shared.data(for: request)
        return try JSONDecoder().decode(CloudReply.self, from: data)
    }

    private func outcome(_ reply: CloudReply) -> AuthOutcome {
        if reply.ok == true, let account = reply.payload?.account {
            return AuthOutcome(ok: true, account: account, code: "", message: "", needsCreate: false, networkError: false)
        }
        let code = reply.code ?? reply.error?.code ?? ""
        let message = reply.message ?? reply.error?.message ?? "云端返回错误 \(code)"
        return AuthOutcome(ok: false, account: nil, code: code, message: message, needsCreate: false, networkError: false)
    }

    public func login(email: String, password: String) async -> AuthOutcome {
        let mail = email.trimmingCharacters(in: .whitespacesAndNewlines).lowercased()
        guard isValidEmail(mail) else { return localFailure("请输入有效的邮箱地址") }
        guard !password.isEmpty else { return localFailure("请输入密码") }
        do {
            let reply = try await post(["action": "email-login", "email": mail, "password": password])
            var result = outcome(reply)
            if !result.ok && (result.code == "BAD_CREDENTIALS" || result.code == "auth/wrong-password") {
                result.needsCreate = true
                result.message = "该邮箱尚未注册账号，或密码不正确。确认无误后可创建云端账号。"
            }
            return result
        } catch {
            return networkFailure()
        }
    }

    private func localFailure(_ message: String) -> AuthOutcome {
        AuthOutcome(ok: false, account: nil, code: "", message: message, needsCreate: false, networkError: false)
    }

    private func networkFailure() -> AuthOutcome {
        AuthOutcome(ok: false, account: nil, code: "", message: "无法连接账号服务，请检查网络后重试。", needsCreate: false, networkError: true)
    }

    public func register(email: String, password: String, name: String, securityWord: String) async -> AuthOutcome {
        let mail = email.trimmingCharacters(in: .whitespacesAndNewlines).lowercased()
        guard isValidEmail(mail) else { return localFailure("请输入有效的邮箱地址") }
        guard password.count >= 6 else { return localFailure("密码至少 6 位") }
        let word = securityWord.trimmingCharacters(in: .whitespacesAndNewlines)
        guard word.count >= 2 else { return localFailure("请填写至少 2 个字的密保词，用于找回密码") }
        do {
            let reply = try await post([
                "action": "email-register",
                "email": mail,
                "password": password,
                "name": name.trimmingCharacters(in: .whitespacesAndNewlines),
                "securityWord": word,
            ])
            return outcome(reply)
        } catch {
            return networkFailure()
        }
    }

    public func verify(account: NfAccount) async -> AuthOutcome {
        do {
            let reply = try await post([
                "action": "session-verify",
                "email": account.email,
                "token": account.token,
                "tokenTs": account.tokenTs,
            ])
            return outcome(reply)
        } catch {
            return networkFailure()
        }
    }
}

/// 本机会话缓存：只存账号视图与 token，不含密码。
public struct SessionStore {
    private let key = "nf.cloud.session"
    private let emailKey = "nf.cloud.lastEmail"

    public init() {}

    public var lastEmail: String {
        UserDefaults.standard.string(forKey: emailKey) ?? ""
    }

    public func load() -> NfAccount? {
        guard let data = UserDefaults.standard.data(forKey: key) else { return nil }
        return try? JSONDecoder().decode(NfAccount.self, from: data)
    }

    public func save(_ account: NfAccount) {
        if let data = try? JSONEncoder().encode(account) {
            UserDefaults.standard.set(data, forKey: key)
        }
        UserDefaults.standard.set(account.email, forKey: emailKey)
    }

    public func clear() {
        UserDefaults.standard.removeObject(forKey: key)
    }
}

/// 会话协调器：启动先按本地缓存进入，再向云端校验续期，失效回登录页。
@MainActor
public final class AccountSession: ObservableObject {
    @Published public private(set) var account: NfAccount?
    @Published public private(set) var restoring = true

    public let client = CloudAccountClient()
    private let store = SessionStore()

    public init() {}

    public var lastEmail: String { store.lastEmail }

    public func restore() async {
        defer { restoring = false }
        guard let cached = store.load() else { return }
        guard cached.hasValidToken else {
            store.clear()
            return
        }
        account = cached
        let result = await client.verify(account: cached)
        if result.ok, let fresh = result.account {
            store.save(fresh)
            account = fresh
        } else if !result.networkError {
            store.clear()
            account = nil
        }
    }

    public func signIn(_ account: NfAccount) {
        store.save(account)
        self.account = account
    }

    public func signOut() {
        store.clear()
        account = nil
    }
}