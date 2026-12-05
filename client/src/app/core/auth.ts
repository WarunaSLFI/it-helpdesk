import { HttpErrorResponse, HttpInterceptorFn } from '@angular/common/http';
import { Injectable, computed, inject, signal } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { catchError, throwError } from 'rxjs';
import { Api, User } from './api';

/** Who is signed in. The session itself is an HttpOnly cookie, so the browser code never sees a token. */
@Injectable({ providedIn: 'root' })
export class Auth {
  private readonly api = inject(Api);
  private loaded = false;

  readonly user = signal<User | null>(null);
  readonly isStaff = computed(() => this.user()?.role === 'Agent' || this.user()?.role === 'Admin');

  async ensureLoaded(): Promise<User | null> {
    if (!this.loaded) {
      try {
        this.user.set(await this.api.me());
      } catch {
        this.user.set(null);
      }
      this.loaded = true;
    }
    return this.user();
  }

  signedIn(user: User) {
    this.user.set(user);
    this.loaded = true;
  }

  async logout() {
    await this.api.logout();
    this.user.set(null);
  }
}

export const authGuard: CanActivateFn = async () => {
  const router = inject(Router);
  return (await inject(Auth).ensureLoaded()) ? true : router.createUrlTree(['/login']);
};

export const guestGuard: CanActivateFn = async () => {
  const router = inject(Router);
  return (await inject(Auth).ensureLoaded()) ? router.createUrlTree(['/tickets']) : true;
};

/** Pages for support staff only; everyone else goes back to their tickets. */
export const staffGuard: CanActivateFn = async () => {
  const router = inject(Router);
  const auth = inject(Auth);
  await auth.ensureLoaded();
  return auth.isStaff() ? true : router.createUrlTree(['/tickets']);
};

/** If the session ends (401), go back to the login page. */
export const sessionInterceptor: HttpInterceptorFn = (req, next) => {
  const router = inject(Router);
  const auth = inject(Auth);
  return next(req).pipe(
    catchError((err) => {
      if (err instanceof HttpErrorResponse && err.status === 401 && !req.url.startsWith('/api/auth/')) {
        auth.user.set(null);
        router.navigateByUrl('/login');
      }
      return throwError(() => err);
    }),
  );
};
