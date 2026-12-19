import SwiftUI

struct HomeView: View {
    let account: NfAccount
    var onSignOut: () -> Void

    private let devices = ["示例 ESP32", "示例树莓派"]

    var body: some View {
        TabView {
            NavigationStack {
                List(devices, id: \.self) { device in
                    NavigationLink(device) {
                        Text("设备控制将在原生模块中实现")
                            .navigationTitle(device)
                    }
                }
                .navigationTitle("设备")
            }
            .tabItem { Label("设备", systemImage: "cpu") }

            NavigationStack {
                List {
                    Text("场景自动化将在原生模块中实现")
                }
                .navigationTitle("场景")
            }
            .tabItem { Label("场景", systemImage: "bolt") }

            NavigationStack {
                List {
                    Section("云端账号") {
                        LabeledContent("邮箱", value: account.email)
                        LabeledContent("昵称", value: account.name.isEmpty ? "未设置" : account.name)
                        LabeledContent("登录方式", value: "邮箱密码")
                    }
                    Section {
                        Label("家庭连接", systemImage: "house")
                        Label("账号与安全", systemImage: "person")
                        Label("设置", systemImage: "gear")
                    }
                    Section {
                        Button("退出登录", role: .destructive, action: onSignOut)
                    }
                }
                .navigationTitle("我的")
            }
            .tabItem { Label("我的", systemImage: "person") }
        }
    }
}
