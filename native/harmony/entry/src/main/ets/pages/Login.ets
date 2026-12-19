import { CloudAccountClient, NfAccount } from '../common/CloudAccount';

/**
 * 登录页：邮箱账号由云端统一校验（与小程序共用账号库），邮箱不存在时先确认再创建，
 * 注册需要昵称（可选）与密保词（找回密码用）。
 */
@Component
export struct Login {
  onLogin: (account: NfAccount) => void = (): void => {};
  initialEmail: string = '';

  private client: CloudAccountClient = new CloudAccountClient();

  @State email: string = '';
  @State password: string = '';
  @State name: string = '';
  @State securityWord: string = '';
  @State agreed: boolean = false;
  @State busy: boolean = false;
  @State message: string = '';
  @State needsCreate: boolean = false;

  aboutToAppear(): void {
    this.email = this.initialEmail;
  }

  private async submit(create: boolean): Promise<void> {
    this.busy = true;
    this.needsCreate = false;
    this.message = '正在连接云端账号服务…';

    const result = create
      ? await this.client.register(this.email, this.password, this.name, this.securityWord)
      : await this.client.login(this.email, this.password);

    this.busy = false;
    const account = result.account;
    if (result.ok && account !== undefined) {
      this.message = '';
      this.onLogin(account);
      return;
    }
    this.needsCreate = result.needsCreate;
    this.message = result.message;
  }

  build() {
    Scroll() {
      Column({ space: 14 }) {
        Text('NovaForge')
          .fontSize(34)
          .fontWeight(FontWeight.Bold)
        Text('原生鸿蒙客户端 · 与手机端共用同一云端账号')
          .fontColor(Color.Gray)
          .fontSize(14)

        TextInput({ text: this.email, placeholder: '邮箱地址' })
          .type(InputType.Email)
          .onChange((value: string) => {
            this.email = value;
            this.needsCreate = false;
          })
        TextInput({ text: this.password, placeholder: '密码' })
          .type(InputType.Password)
          .onChange((value: string) => {
            this.password = value;
          })

        if (this.needsCreate) {
          Column({ space: 10 }) {
            Text('这个邮箱还没有云端账号')
              .fontSize(15)
              .fontWeight(FontWeight.Medium)
            Text('确认邮箱与密码后可直接创建，创建后电脑与平板也能用同一账号登录。')
              .fontSize(12)
              .fontColor(Color.Gray)
            TextInput({ text: this.name, placeholder: '昵称（可选）' })
              .onChange((value: string) => {
                this.name = value;
              })
            TextInput({ text: this.securityWord, placeholder: '密保词（至少 2 个字，找回密码用）' })
              .onChange((value: string) => {
                this.securityWord = value;
              })
            Row({ space: 12 }) {
              Button(this.busy ? '创建中…' : '创建并登录')
                .enabled(!this.busy)
                .onClick(() => {
                  this.submit(true);
                })
              Button('取消')
                .backgroundColor('#EFE9E1')
                .fontColor('#5C534B')
                .onClick(() => {
                  this.needsCreate = false;
                  this.message = '已取消创建，可换个已有邮箱登录。';
                })
            }
          }
          .padding(16)
          .width('100%')
          .borderRadius(12)
          .backgroundColor('#F6F1EA')
          .alignItems(HorizontalAlign.Start)
        }

        Row({ space: 6 }) {
          Checkbox()
            .select(this.agreed)
            .onChange((value: boolean) => {
              this.agreed = value;
            })
          Text('同意《隐私政策》和《用户协议》')
            .fontSize(13)
        }

        Button(this.busy ? '登录中…' : '登录')
          .width('100%')
          .enabled(this.agreed && this.email.length > 0 && this.password.length > 0 && !this.busy)
          .onClick(() => {
            this.submit(false);
          })

        if (this.message.length > 0) {
          Text(this.message)
            .fontSize(12)
            .fontColor('#B4553F')
            .width('100%')
        }

        Text('密码只在云端校验，本机仅缓存 30 天会话；Gitee / GitHub 授权仍为接入中。')
          .fontSize(12)
          .fontColor(Color.Gray)
      }
      .padding(24)
      .width('100%')
      .justifyContent(FlexAlign.Center)
    }
    .width('100%')
    .height('100%')
  }
}