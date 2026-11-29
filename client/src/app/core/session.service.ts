import { Injectable, computed, signal } from '@angular/core';
import { UserProfile } from './models';

@Injectable({ providedIn: 'root' })
export class SessionService {
  readonly user = signal<UserProfile | null>(null);
  readonly isAdmin = computed(() => this.user()?.role === 'Admin');
  readonly name = computed(() => this.user()?.fullName || this.user()?.email || '');

  set(user: UserProfile | null) {
    this.user.set(user);
  }
}
