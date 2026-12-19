import SwiftUI

// 登录页：邮箱账号由云端统一校验（与小程序共用账号库）。
struct LoginView: View {
    let client: CloudAccountClient
    var onLogin: (NfAccount) -> Void

    @State private var email: String
    @State private var password = ""
    @State private var nickname = ""
    @State private var securityWord = ""
    @State private var agreed = false
    @State private var busy = false
    @State private var message = ""
    @State private var needsCreate = false

    init(client: CloudAccountClient, initialEmail: String = "", onLogin: @escaping (NfAccount) -> Void) {
        self.client = client
        self.onLogin = onLogin
        _email = State(initialValue: initialEmail)
    }

    var body: some View {
        NavigationStack {
            Form {
                Section {
                    Text("NovaForge")
                        .font(.largeTitle.bold())
                    Text("原生 iOS 客户端 · 与电脑、平板共用同一云端账号")
                        .foregroundStyle(.secondary)
                }

                Section("云端账号") {
                    TextField("邮箱地址", text: $email)
                        .keyboardType(.emailAddress)
                        .textInputAutocapitalization(.never)
                        .autocorrectionDisabled()
                    SecureField("密码", text: $password)
                }
                if needsCreate {
                    Section("创建云端账号") {
                        Text("这个邮箱还没有云端账号，确认密码后可直接创建。")
                            .font(.footnote)
                            .foregroundStyle(.secondary)
                        TextField("昵称（可选）", text: $nickname)
                        TextField("密保词（至少 2 个字，找回密码用）", text: $securityWord)
                        Button(busy ? "创建中…" : "创建并登录") {
                            Task { await submit(create: true) }
                        }
                        .disabled(busy || securityWord.count < 2)
                    }
                }
                Section {
                    Toggle("同意《隐私政策》和《用户协议》", isOn: $agreed)
                    Button(busy ? "登录中…" : "登录") {
                        Task { await submit(create: false) }
                    }
                    .disabled(!agreed || email.isEmpty || password.isEmpty || busy)
                    if !message.isEmpty {
                        Text(message)
                            .font(.footnote)
                            .foregroundStyle(.red)
                    }
                }

                Section {
                    Text("密码只在云端校验，本机仅缓存 30 天会话；Gitee / GitHub 授权仍为接入中。")
                        .font(.footnote)
                        .foregroundStyle(.secondary)
                }
            }
            .navigationTitle("登录")
        }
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
