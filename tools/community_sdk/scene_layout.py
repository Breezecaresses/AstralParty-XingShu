"""Preview geometry in local pixels. No Tk, game, or user data needed."""
from dataclasses import dataclass


@dataclass(frozen=True)
class RoomLayout:
    cards: tuple
    head: int
    banners: tuple
    banner_height: int
    gap: int


def banner_anchor(hero, height, cards_top, cards_bottom, warning_bottom=0):
    """PlayerCardBadgeHost.RenderBannerStack, with the whole grid as the card on phones."""
    start = 76
    if hero:
        if cards_top >= 28 + 4:
            start = max(3, (cards_top - 28) // 2)
        elif 0 < cards_bottom <= height - 28 - 8:
            start = cards_bottom + 6
        else:
            start = 6
    return max(start, warning_bottom + 6) if warning_bottom else start


def room_layout(width, height, hero, requested, warning_bottom=0, credit=False):
    """Keep the original anchor when more banners arrive. Clip whole rows at the edge."""
    cols = 4 if width > 590 or (width >= 500 and height < 330) else 2
    gap = 10 if cols == 4 else 6
    rows = 4 // cols
    head = max(60, min(height // 4, 105))
    line = 28 if hero else 32
    step = line + 6
    # A short two-row selection screen reserves the footer for banners, leaving
    # only a small strip of the map above the cards. Never insert one between seats.
    footer = hero and rows == 2 and height < 330 and requested and not warning_bottom
    grid_min = 92 if rows == 1 else 130
    if credit:
        grid_min += (16 if hero else 10) * rows
    if footer:
        head = 14
        count = min(requested, max(0, (height - head - grid_min - 8) // step))
        end = height - count * step - 8 if count else height
    else:
        start = banner_anchor(hero, height, head, height, warning_bottom)
        count = min(requested, max(0, (height - start - grid_min) // step))
        head = max(head, warning_bottom + 6, start + count * step if count else 0)
        end = height
    cell = (width - gap) // cols
    tall = (end - head - gap) // rows
    cards = []
    for i in range(4):
        cx = width // 2 + int((i % cols - (cols - 1) / 2) * cell)
        half = (cell - gap) // 2
        top = head + i // cols * tall
        cards.append((cx - half, top, cx + half, top + tall - gap))
    if footer:
        # Account for the last gutter and the odd spare pixel after integer division.
        start = banner_anchor(hero, height, head, cards[-1][3])
    return RoomLayout(tuple(cards), head, tuple(start + i * step for i in range(count)), line, gap)


def credit_rect(width, hero, compact):
    """CreditGuardRuntime badge bounds, scaled down for a narrow preview card."""
    if hero:
        left = min(64, max(38, width - (124 if compact else 146)))
        top = 6 if compact else 8
        return left, top, min(width - 10, left + 192), top + (20 if compact else 26)
    # Waiting-room cards reserve 130 px for the portrait and 116 for the
    # vertical stack where possible. Scale the reserves with a smaller card.
    if width >= 130 + 136 + 116:
        span = min(192, width - 130 - 116)
        left = min(max(130, round(width * .28)), width - span - 116)
        return left, 6, left + span, 26 if compact else 34
    left = min(130, max(7, width - (130 if compact else 252)))
    return left, 6, min(width - 62, left + max(58, width // 2 - 12)), 26 if compact else 34


def card_badges(width, limit, widths, hero, credit, compact):
    """Yield visible pill rectangles in provider order, above the name strip."""
    flow = hero and credit is not None
    height = (20 if compact else 24) if flow else (20 if compact else 26)
    start = max(8, credit[0]) if flow else 8
    x = start
    y = credit[3] + 5 if flow else 8
    edge = width - 10
    for wanted in widths:
        if flow:
            if x > start and x + wanted > edge:
                x, y = start, y + height + 4
            # A compact card uses its left strip for the portrait even below the
            # credit mark. Ellipsize a long label rather than painting over it.
            left = max(start if compact else 8, min(x, edge - wanted))
        else:
            left = max(8, edge - wanted)
            if credit and y < credit[3] + 3:
                left = max(left, credit[2] + 4)
        if y + height > limit:
            return
        right = min(edge, left + wanted)
        yield left, y, right, y + height
        if flow:
            x = right + 6
        else:
            y += height + 4


def fork_sample(bounds, sockets, blocked):
    """Choose one clear example junction. A thumbnail cannot supply real exit priorities."""
    x, y, w, h = bounds
    spots = sorted(sockets, key=lambda spot: abs(spot[0] - x - w*.72) + abs(spot[1] - y - h*.72))
    # A hand-picked screenshot may have no annotated tiles. The marked example
    # remains a preview overlay, independent of the clickable socket table.
    fallback = [(x+w*fx, y+h*fy, 20) for fy in (.84, .68, .47, .28) for fx in (.80, .35, .63, .49, .19)]
    for px, py, radius in spots + fallback:
        length = max(30, min(58, radius*1.95))
        l, t, r, b = px-length-6, py-length-6, px+length+6, py+17
        if l < x or r > x+w or t < y or b > y+h:
            continue
        if not any(rect and l < rect[2] and r > rect[0] and t < rect[3] and b > rect[1] for rect in blocked):
            return px, py, length
    return None
