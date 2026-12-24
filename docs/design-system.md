# Shared Frontend Design System

All four team members share one visual identity built with **Tailwind CSS v4**, **shadcn/ui (Radix UI primitives)**, and **Lucide Icons**. Do not install a second UI library or write custom CSS for modals, dropdowns, or selects.

## 1. Design Tokens (`apps/web/src/index.css`)

| Token | Value | Usage |
| :--- | :--- | :--- |
| `--color-canvas` | `#F8FAFC` (Slate 50) | Page and editor workspace background |
| `--color-surface` | `#FFFFFF` | Document paper, cards, dialogs, top header |
| `--color-border` | `#E2E8F0` (Slate 200) | Card outlines, toolbar dividers, input borders |
| `--color-primary` | `#4F46E5` (Indigo 600) | Primary buttons, active toolbar states, focus rings |
| `--color-primary-hover` | `#4338CA` (Indigo 700) | Hover state on primary actions |
| `--color-text` | `#0F172A` (Slate 900) | Primary headings and body copy |
| `--color-muted` | `#64748B` (Slate 500) | Metadata, timestamps, secondary labels |
| `--color-danger` | `#DC2626` (Red 600) | Delete actions, error messages |
| `--color-success` | `#16A34A` (Green 600) | Saved status, verified email badge |
| `--color-warning` | `#D97706` (Amber 600) | Reconnecting / read-only banners |

## 2. Typography & Spacing

- **UI Font:** `Inter` (loaded via Google Fonts in `apps/web/index.html`).
- **Selectable Editor Fonts:** `Inter`, `Merriweather`, `Georgia`, `JetBrains Mono`, `Arial`.
- **Selectable Editor Font Sizes:** `12px`, `14px`, `16px` (default), `18px`, `24px`, `32px`.
- **Spacing Scale:** Standard Tailwind `4px` increments (`p-4`, `gap-3`, `space-y-4`).
- **Border Radius:** `rounded-lg` (`8px`) for cards and dialogs; `rounded-md` (`6px`) for buttons and inputs.

## 3. Shared Components (Installed Once in Foundation)

Located in `apps/web/src/components/ui/`:
- `Button`, `Input`, `Label`, `Dialog`, `DropdownMenu`, `Select`, `Tooltip`, `Badge`, `Avatar`, `Skeleton`, `Sonner` (toast notifications).

Shared app-level components in `apps/web/src/components/`:
- `AppHeader.tsx` — Brand mark, navigation back to `/dashboard`, user avatar/logout menu.
- `DocumentCard.tsx` — Document title, owner/role badge, last updated timestamp, overflow menu (Rename, Share, Delete for owners).
- `EmptyState.tsx` — Icon, short title, description, and optional primary action button.

## 4. Screen & Flow Patterns

- **Auth Pages (`/login`, `/register`, `/verify-email`):** Centered `max-w-md` card on `#F8FAFC` canvas with Google SSO button separated by a clean `"or continue with email"` divider.
- **Dashboard (`/dashboard`):** Top header + `"New Document"` button + two clear tabs/sections: **Owned by me** and **Shared with me** in a responsive grid (`grid-cols-1 sm:grid-cols-2 lg:grid-cols-4 gap-4`).
- **Editor (`/docs/:id`):**
  1. Sticky top bar (`h-14`): Back link, inline editable title, live collaborator avatars, connection status badge (`Saved` / `Syncing` / `Reconnecting` / `View only`), and **Share** button (visible to Owner).
  2. Sticky formatting toolbar (hidden or disabled for Viewers): Undo/Redo, Font Family Select, Font Size Select, Bold/Italic/Underline/Strike, Bullet List, Ordered List, Text Alignment.
  3. Centered paper canvas (`max-w-[816px] min-h-[1056px] mx-auto my-6 bg-white border rounded-lg p-12 shadow-sm`).
- **Share Dialog:** Triggered from Dashboard or Editor header. Top section: invite user by email + role (`Viewer`/`Editor`). Middle section: list of invited people with role dropdown and Remove button. Bottom section: General Access (`Restricted` vs `Anyone with the link` + `Viewer`/`Editor`) + `"Copy link"` button with toast confirmation.

## 5. Accessibility & Required UI States

- Every icon-only button (toolbar controls, close icons, menu triggers) must have `aria-label` and a `Tooltip`.
- Every async view must handle **Loading** (`Skeleton`), **Error** (clear message + Retry button), and **Empty** (`EmptyState`).
- Keyboard navigation and focus trapping in dialogs/menus come from Radix UI primitives—never replace them with clickable `<div>` elements.

