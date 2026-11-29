import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { of, throwError } from 'rxjs';
import { describe, expect, it } from 'vitest';
import { ApiService } from '../../core/api.service';
import { SupportHubService } from '../../core/support-hub.service';
import { SupportPage } from './support';

const conversation = {
  id: '11111111-1111-1111-1111-111111111111',
  channel: 'Text',
  status: 'Open',
  intent: null,
  summary: null,
  resolutionStatus: 'Open',
  startedAt: '2026-11-27T00:00:00Z',
  endedAt: null,
  messages: [],
};

function hub() {
  return { state: signal('idle'), connect: () => Promise.resolve(), interrupt: () => Promise.resolve() };
}

describe('SupportPage', () => {
  it('asks for confirmation before a cancellation is applied', () => {
    TestBed.configureTestingModule({
      imports: [SupportPage],
      providers: [
        provideRouter([]),
        {
          provide: ApiService,
          useValue: {
            orders: () => of([{ orderNumber: 'ORD-1001', status: 'Placed', total: 20, shippingAddress: '1 Main', placedAt: '2026-11-27T00:00:00Z', items: [] }]),
            conversations: () => of([conversation]),
            messages: () => of([]),
            logout: () => of(null),
            sendMessage: () => of({
              interrupted: false,
              needsConfirmation: true,
              message: { id: 'm1', role: 'Assistant', content: 'Reply yes to confirm.', createdAt: '2026-11-27T00:00:00Z', citations: [{ documentId: 'd', title: 'Returns', chunkIndex: 0, page: 1, excerpt: '' }] },
            }),
          },
        },
        { provide: SupportHubService, useValue: hub() },
      ],
    });
    const fixture = TestBed.createComponent(SupportPage);
    fixture.detectChanges();
    fixture.componentInstance.open(conversation);
    fixture.componentInstance.draft.set('Please cancel order ORD-1001');
    fixture.componentInstance.send();
    fixture.detectChanges();
    expect(fixture.nativeElement.textContent).toContain('Nothing changes until you confirm');
    expect(fixture.nativeElement.textContent).toContain('ORD-1001');
    expect(fixture.nativeElement.textContent).toContain('Returns');
    expect(fixture.nativeElement.textContent).toContain('page 1');
  });

  it('explains a denied microphone and leaves typing available', async () => {
    Object.defineProperty(navigator, 'mediaDevices', {
      configurable: true,
      value: { getUserMedia: () => Promise.reject(new Error('denied')) },
    });
    TestBed.configureTestingModule({
      imports: [SupportPage],
      providers: [
        provideRouter([]),
        {
          provide: ApiService,
          useValue: {
            orders: () => of([]),
            conversations: () => of([conversation]),
            messages: () => of([]),
            logout: () => of(null),
          },
        },
        { provide: SupportHubService, useValue: hub() },
      ],
    });
    const fixture = TestBed.createComponent(SupportPage);
    fixture.detectChanges();
    fixture.componentInstance.open(conversation);
    await fixture.componentInstance.listen();
    fixture.detectChanges();
    expect(fixture.nativeElement.textContent).toContain('Microphone permission was denied');
    expect(fixture.nativeElement.querySelector('input[name="draft"]')).not.toBeNull();
  });
});
