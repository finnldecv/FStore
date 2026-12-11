# Backlog

One prioritised list. It replaces the follow-ups that were scattered through the tracker's Open Questions. Pick the next spec from the top.

## Next: Phase 7, storefront and admin features (`docs/project-plan.md`)

1. A real payment provider behind `IPaymentGateway`, and a refund path for cancelling a paid order (today: no refund). (Admin ship/deliver, the cancellation reason and order emails: spec 12, done; gallery, low-stock, sort, sale price, 404 page and SEO tags: spec 11, done.)
2. Order emails: an SMTP relay for production (spec 12 Q6), `ShippedAt` / `DeliveredAt` timestamps for the customer, a tracking number, and exactly-once sending if a provider offers an idempotency key.

## Reliability and operations

5. Basket outbox, or moving Basket off Redis. Today a publish with the broker down is a 503 and the retry reuses one `CheckoutId`; this removes the remaining window.
6. A way to resolve a checkout attempt that never reaches Order (an operator command or admin endpoint instead of `redis-cli DEL`, see `deployment.md`).
7. An index on `RefreshTokens.ExpiresAt` if the table grows enough for the cleanup scan to matter (its own migration unit).
8. Check production data for duplicate `PaymentRecords.OrderId` before the unique-index migration is applied.

## Security and polish

9. CSP: `style-src 'unsafe-inline'` (React inline styles) and `img-src` defaults to `https:` unless `IMAGE_ORIGINS` is set.
10. Image upload and storage (products use a pasted URL today).
11. Server-side "add N" for the basket, so two simultaneous adds cannot lose one.
12. A segmented quantity stepper in the cart row, and new / rating data on cards (sale price is done, spec 11).
15. Prerendering if search traffic matters (page titles and meta tags are client-side only), and the other list filters in the URL (only the sort is).
13. Basket handlers repeat length and empty checks that validators already do; keep one place.
14. Purging old secrets from git history (`git filter-repo`): your decision; rotation is required either way.

## Users and vendors (spec 16 follow-ups)

16. Vendor sign-up, approval or a "become a vendor" request (today only an Admin assigns the role).
17. Per-user permissions beyond the three roles.
18. Creating and deleting users from the admin panel, and an admin password reset.
19. Paging on the product admin list (it reads one page of 100 for an Admin and 50 for a Vendor) and a vendor picker that searches, for more than 50 vendors.
