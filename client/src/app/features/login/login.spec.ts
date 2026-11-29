import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { of, throwError } from 'rxjs';
import { describe, expect, it, vi } from 'vitest';
import { ApiService } from '../../core/api.service';
import { LoginPage } from './login';

describe('LoginPage', () => {
  it('shows a validation message before calling the API', () => {
    const api = { xsrf: vi.fn(), login: vi.fn() };
    TestBed.configureTestingModule({
      imports: [LoginPage],
      providers: [provideRouter([]), { provide: ApiService, useValue: api }],
    });
    const fixture = TestBed.createComponent(LoginPage);
    fixture.detectChanges();
    fixture.componentInstance.form.controls.email.setValue('');
    fixture.componentInstance.submit();
    fixture.detectChanges();
    expect(fixture.nativeElement.textContent).toContain('Enter the email and password');
    expect(api.login).not.toHaveBeenCalled();
  });

  it('shows an error when the password is rejected', () => {
    const api = {
      xsrf: () => of('token'),
      login: () => throwError(() => new Error('rejected')),
    };
    TestBed.configureTestingModule({
      imports: [LoginPage],
      providers: [provideRouter([]), { provide: ApiService, useValue: api }],
    });
    const fixture = TestBed.createComponent(LoginPage);
    fixture.detectChanges();
    fixture.componentInstance.submit();
    fixture.detectChanges();
    expect(fixture.nativeElement.textContent).toContain('was not recognized');
  });
});
