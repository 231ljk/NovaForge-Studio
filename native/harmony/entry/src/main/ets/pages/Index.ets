import { Login } from './Login';
import { Home } from './Home';
import { CloudAccountClient, NfAccount, SessionStore, hasValidToken } from '../common/CloudAccount';
import common from '@ohos.app.ability.common';

/**
 * 启动流程：先按本地会话直接进入（断网可用），再向云端校验续期，失效则回登录页。
 */
@Entry
@Component
struct Index {
  @State account: NfAccount | undefined = undefined;
  @State initialEmail: string = '';
  private store?: SessionStore;

  aboutToAppear(): void {
    this.restore();
  }

  private ensureStore(): SessionStore | undefined {
    if (this.store === undefined) {
      const ctx = getContext(this) as common.UIAbilityContext;
      this.store = new SessionStore(ctx);
    }
    return this.store;
  }

  private async restore(): Promise<void> {
    const store = this.ensureStore();
    if (store === undefined) return;

    this.initialEmail = await store.lastEmail();
    const cached = await store.load();
    if (cached === undefined || !hasValidToken(cached)) return;

    this.account = cached;
    const verified = await new CloudAccountClient().verify(cached);
    const fresh = verified.account;
    if (verified.ok && fresh !== undefined) {
      this.account = fresh;
      await store.save(fresh);
    } else if (!verified.networkError) {
      await store.clear();
      this.account = undefined;
    }
  }

  build() {
    Column() {
      if (this.account === undefined) {
        Login({
          initialEmail: this.initialEmail,
          onLogin: (account: NfAccount): void => {
            const store = this.ensureStore();
            if (store !== undefined) {
              store.save(account);
            }
            this.account = account;
          }
        })
      } else {
        Home({
          account: this.account as NfAccount,
          onSignOut: (): void => {
            const store = this.ensureStore();
            if (store !== undefined) {
              store.clear();
            }
            this.account = undefined;
          }
        })
      }
    }
    .width('100%')
    .height('100%')
  }
}
