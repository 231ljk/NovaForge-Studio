import SwiftUI

// 登录页：邮箱账号由云端统一校验（与小程序、iOS、Android、鸿蒙共用同一账号库）。
public struct LoginView: View {
    public let client: CloudAccountClient
    public var initialEmail: String = ""
    public var onLogin: (NfAccount) -> Void

    @State private var email: String
    @State private var password = ""
    @State private var nickname = ""
    @State private var securityWord = ""
    @State private var agreed = false
    @State private var busy = false
    @State private var message = ""
    @State private var needsCreate = false

    public init(client: CloudAccountClient, initialEmail: String = "", onLogin: @escaping (NfAccount) -> Void) {
        self.client = client
        self.initialEmail = initialEmail
        self.onLogin = onLogin
        _email = State(initialValue: initialEmail)
    }

    public var body: some View {
        VStack(spacing: 18) {
            VStack(spacing: 6) {
                Text("NovaForge")
                    .font(.system(size: 34, weight: .bold))
                Text("原生 macOS 客户端 · 与手机、平板共用同一云端账号")
                    .foregroundStyle(.secondary)
            }

            VStack(spacing: 10) {
                TextField("邮箱地址", text: $email)
                    .textFieldStyle(.roundedBorder)
                SecureField("密码", text: $password)
                    .textFieldStyle(.roundedBorder)
                if needsCreate {
                    TextField("昵称（可选）", text: $nickname)
                        .textFieldStyle(.roundedBorder)
                    TextField("密保词（至少 2 个字，找回密码用）", text: $securityWord)
                        .textFieldStyle(.roundedBorder)
                    Button(busy ? "创建中…" : "创建云端账号并登录") {
                        Task { await submit(create: true) }
                    }
                    .disabled(busy || securityWord.count < 2)
                }
            }

            Toggle("同意《隐私政策》和《用户协议》", isOn: $agreed)
                .toggleStyle(.checkbox)
            Button(busy ? "登录中…" : "登录") {
                Task { await submit(create: false) }
            }
            .buttonStyle(.borderedProminent)
            .disabled(!agreed || email.isEmpty || password.isEmpty || busy)

            if !message.isEmpty {
                Text(message)
                    .font(.footnote)
                    .foregroundStyle(.red)
            }

            Text("密码只在云端校验，本机仅缓存 30 天会话；Gitee / GitHub 授权仍为接入中。")
                .font(.footnote)
                .foregroundStyle(.secondary)
        }
        .frame(minWidth: 520, minHeight: 560)
    }

    @MainActor
    private func submit(create: Bool) async {
        busy = true
        needsCreate = false
        message = "正在连接云端账号服务…"

        let result: AuthOutcome
        if create {
            result = await client.register(email: email, password: password, name: nickname, securityWord: securityWord)
        } else {
            result = await client.login(email: email, password: password)
        }

        busy = false
        if result.ok, let account = result.account {
            message = ""
            onLogin(account)
            return
        }
        needsCreate = result.needsCreate
        message = result.message
    }
}
