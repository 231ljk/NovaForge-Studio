import { NfAccount } from '../common/CloudAccount';

@Component
export struct Home {
  account: NfAccount | undefined = undefined;
  onSignOut: () => void = (): void => {};

  @State currentTab: number = 0;
  private devices: string[] = ['示例 ESP32', '示例树莓派'];

  @Builder
  accountTab() {
    Column({ space: 10 }) {
      Text(this.account ? (this.account.name.length > 0 ? this.account.name : this.account.email) : '未登录')
        .fontSize(22)
        .fontWeight(FontWeight.Bold)
      Text(this.account ? this.account.email : '')
        .fontSize(13)
        .fontColor(Color.Gray)
      Divider().margin({ top: 8, bottom: 8 })
      Text(`角色：${this.account ? this.account.roleLabels.join(' / ') : '-'}`)
        .fontSize(14)
      Text(`家庭：${this.account && this.account.homeName.length > 0 ? this.account.homeName : '未命名'}`)
        .fontSize(14)
      Divider().margin({ top: 8, bottom: 8 })
      Button('退出登录')
        .onClick(() => {
          this.onSignOut();
        })
    }
    .padding(20)
    .width('100%')
    .alignItems(HorizontalAlign.Start)
  }

  build() {
    Tabs({ barPosition: BarPosition.End, index: this.currentTab }) {
      TabContent() {
        List({ space: 12 }) {
          ForEach(this.devices, (device: string) => {
            ListItem() {
              Text(device)
                .fontSize(18)
                .padding(20)
                .width('100%')
            }
          }, (device: string) => device)
        }
        .padding(16)
        .width('100%')
        .height('100%')
      }
      .tabBar('设备')

      TabContent() {
        Text('场景自动化将在原生模块中实现')
          .padding(24)
      }
      .tabBar('场景')

      TabContent() {
        this.accountTab()
      }
      .tabBar('我的')
    }
    .width('100%')
    .height('100%')
    .onChange((index: number) => {
      this.currentTab = index;
    })
  }
}
