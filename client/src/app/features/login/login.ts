import { Component, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { Router } from '@angular/router';
import { ApiService } from '../../core/api.service';
import { SessionService } from '../../core/session.service';
import { XsrfStore } from '../../core/xsrf.store';

@Component({
  selector: 'app-login',
  imports: [ReactiveFormsModule],
  templateUrl: './login.html',
  styleUrl: './login.scss',
})
export class LoginPage {
  private readonly api = inject(ApiService);
  private readonly session = inject(SessionService);
  private readonly xsrf = inject(XsrfStore);
  private readonly router = inject(Router);
  private readonly formBuilder = inject(FormBuilder);

  readonly error = signal('');
  readonly form = this.formBuilder.nonNullable.group({
    email: ['customer@example.com', [Validators.required, Validators.email]],
    password: ['Password123!', Validators.required],
  });

  submit() {
    if (this.form.invalid) {
      this.error.set('Enter the email and password for a demo account.');
      return;
    }
    const { email, password } = this.form.getRawValue();
    this.api.login(email, password).subscribe({
      next: (user) => {
        this.session.set(user);
        this.api.xsrf().subscribe({
          next: (issued) => {
            this.xsrf.set(issued.token);
            this.router.navigateByUrl(user.role === 'Admin' ? '/admin' : '/support');
          },
          error: () => this.error.set('The support service is unavailable.'),
        });
      },
      error: () => this.error.set('That email or password was not recognized.'),
    });
  }
}
