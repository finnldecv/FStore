# Backlog

One prioritised list. It replaces the follow-ups that were scattered through the tracker's Open Questions. Pick the next spec from the top.

## Next: Phase 7, storefront and admin features (`docs/project-plan.md`)

1. Admin order management: list, ship, deliver (`MarkAsShipped` exists in the domain only, no endpoints).
2. Show the cancellation reason: add `CancellationReason` to `OrderDto`.
3. Product gallery and a low-stock indicator; sorting and sale price; 404 page and SEO tags; order emails.
4. A real payment provider behind `IPaymentGateway`, and a refund path for cancelling a paid order (today: no refund).

## Reliability and operations

5. Basket outbox, or moving Basket off Redis. Today a publish with the broker down is a 503 and the retry reuses one `CheckoutId`; this removes the remaining window.
6. A way to resolve a checkout attempt that never reaches Order (an operator command or admin endpoint instead of `redis-cli DEL`, see `deployment.md`).
7. An index on `RefreshTokens.ExpiresAt` if the table grows enough for the cleanup scan to matter (its own migration unit).
8. Check production data for duplicate `PaymentRecords.OrderId` before the unique-index migration is applied.

## Security and polish

9. CSP: `style-src 'unsafe-inline'` (React inline styles) and `img-src` defaults to `https:` unless `IMAGE_ORIGINS` is set.
10. Image upload and storage (products use a pasted URL today).
11. Server-side "add N" for the basket, so two simultaneous adds cannot lose one.
12. A segmented quantity stepper in the cart row, and sale / new / rating data on cards.
13. Basket handlers repeat length and empty checks that validators already do; keep one place.
14. Purging old secrets from git history (`git filter-repo`): your decision; rotation is required either way.
