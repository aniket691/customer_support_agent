import { Injectable, signal } from '@angular/core';

@Injectable({ providedIn: 'root' })
export class XsrfStore {
  readonly token = signal('');

  set(token: string) {
    this.token.set(token);
  }
}
