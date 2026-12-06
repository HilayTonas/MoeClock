// MoeClock — a desktop clock built from animated number GIFs.
// Copyright (C) 2026 desuintegral
// SPDX-License-Identifier: GPL-2.0-or-later

import Clutter from 'gi://Clutter';
import Cogl from 'gi://Cogl';
import GdkPixbuf from 'gi://GdkPixbuf';
import Gio from 'gi://Gio';
import GLib from 'gi://GLib';
import GObject from 'gi://GObject';
import St from 'gi://St';

import {Extension} from 'resource:///org/gnome/shell/extensions/extension.js';
import * as Main from 'resource:///org/gnome/shell/ui/main.js';

const GifDigit = GObject.registerClass(
class GifDigit extends St.Widget {
    _init(assets) {
        super._init({
            reactive: false,
            x_expand: false,
            y_expand: false,
        });

        this._assets = assets;
        this._digit = null;
        this._frames = [];
        this._delays = [];
        this._frameIndex = 0;
        this._timeoutId = 0;
        this._active = false;

        this.set_content_gravity(Clutter.ContentGravity.RESIZE_FILL);
        this.set_content_scaling_filters(
            Clutter.ScalingFilter.NEAREST,
            Clutter.ScalingFilter.NEAREST);

        this.connect('destroy', () => this._clearTimer());
    }

    setDigit(value) {
        value = String(value);
        if (value === this._digit)
            return;

        const assets = this._assets[value];
        if (!assets)
            return;

        this._digit = value;
        this._frames = assets.frames;
        this._delays = assets.delays;
        this._frameIndex = 0;
        this._clearTimer();

        if (this._active)
            this._playFrame();
        else
            this.content = this._frames[0] ?? null;
    }

    setActive(active) {
        if (this._active === active)
            return;

        this._active = active;
        if (active) {
            this._frameIndex = 0;
            this._playFrame();
        } else {
            this._clearTimer();
        }
    }

    _playFrame() {
        this._clearTimer();

        if (!this._frames.length) {
            this.content = null;
            return;
        }

        this.content = this._frames[this._frameIndex];

        const delay = Math.max(20, this._delays[this._frameIndex] ?? 100);
        this._timeoutId = GLib.timeout_add(GLib.PRIORITY_DEFAULT, delay, () => {
            this._timeoutId = 0;
            if (!this._active)
                return GLib.SOURCE_REMOVE;

            this._frameIndex = (this._frameIndex + 1) % this._frames.length;
            this._playFrame();
            return GLib.SOURCE_REMOVE;
        });
    }

    _clearTimer() {
        if (this._timeoutId) {
            GLib.source_remove(this._timeoutId);
            this._timeoutId = 0;
        }
    }
});

const Colon = GObject.registerClass(
class Colon extends St.DrawingArea {
    _init() {
        super._init({
            reactive: false,
            x_expand: false,
            y_expand: false,
        });

        this.connect('repaint', () => this._repaint());
    }

    _repaint() {
        const cr = this.get_context();
        if (!cr)
            return;

        const [width, height] = this.get_surface_size();
        if (width <= 0 || height <= 0)
            return;

        const radius = Math.min(width * 0.30, height * 0.045);
        const centerX = width / 2;
        const dots = [height * 0.37, height * 0.63];

        cr.setSourceRGBA(0.93, 0.94, 1.0, 0.10);
        for (const y of dots) {
            cr.arc(centerX, y, radius * 2.2, 0, 2 * Math.PI);
            cr.fill();
        }

        cr.setSourceRGBA(0.96, 0.97, 1.0, 0.95);
        for (const y of dots) {
            cr.arc(centerX, y, radius, 0, 2 * Math.PI);
            cr.fill();
        }
    }
});

export default class GifClockExtension extends Extension {
    enable() {
        this._settings = this.getSettings();
        this._interfaceSettings = new Gio.Settings({
            schema_id: 'org.gnome.desktop.interface',
        });

        this._assets = this._loadAssets();
        this._digitAssets = this._assets.digits;

        this._digits = [];
        this._secondsActors = [];
        this._colons = [];
        this._secondsVisible = null;
        this._hourTensVisible = true;
        this._clockTimerId = 0;
        this._dateKey = null;
        this._dateText = '';
        this._digitHeight = 100;
        this._panelWidth = 0;
        this._panelHeight = 0;
        this._panelX = 0;
        this._panelY = 0;
        this._drag = null;
        this._savingPosition = false;

        this._dateFormatter = new Intl.DateTimeFormat(undefined, {
            weekday: 'long',
            day: 'numeric',
            month: 'long',
        });

        this._buildWidget();

        this._settings.connectObject(
            'changed', (settings, key) => this._onSettingChanged(key),
            this);
        this._interfaceSettings.connectObject(
            'changed::clock-format', () => this._tick(),
            this);
        Main.layoutManager.connectObject(
            'monitors-changed', () => {
                this._applyLayout();
                this._tick();
            },
            this);

        this._applySettings();
        this._tick();
        this._clockTimerId = GLib.timeout_add(
            GLib.PRIORITY_DEFAULT, 1000, () => {
                this._tick();
                return GLib.SOURCE_CONTINUE;
            });
    }

    disable() {
        if (this._clockTimerId) {
            GLib.source_remove(this._clockTimerId);
            this._clockTimerId = 0;
        }

        if (this._root) {
            this._root.destroy();
            this._root = null;
        }

        this._digits = null;
        this._secondsActors = null;
        this._colons = null;
        this._dateFormatter = null;
        this._assets = null;
        this._digitAssets = null;

        if (this._settings) {
            this._settings.disconnectObject(this);
            this._settings = null;
        }
        if (this._interfaceSettings) {
            this._interfaceSettings.disconnectObject(this);
            this._interfaceSettings = null;
        }
        Main.layoutManager.disconnectObject(this);
    }

    _loadAssets() {
        const assetsDir = this.dir.get_child('assets');
        const manifestPath = assetsDir.get_child('digits.json').get_path();
        const [ok, contents] = GLib.file_get_contents(manifestPath);

        if (!ok)
            throw new Error(`Unable to read ${manifestPath}`);

        const manifest = JSON.parse(new TextDecoder().decode(contents));
        const width = manifest.width;
        const height = manifest.height;

        const coglContext = global.stage.context
            .get_backend()
            .get_cogl_context();
        const framesDir = assetsDir.get_child('frames');
        const digits = {};

        for (const [digit, info] of Object.entries(manifest.digits)) {
            const frames = [];
            for (let i = 0; i < info.frames; i++) {
                const name = `${String(i).padStart(2, '0')}.png`;
                const file = framesDir.get_child(digit).get_child(name);
                const pixbuf = GdkPixbuf.Pixbuf.new_from_file(file.get_path());

                if (pixbuf.get_width() !== width ||
                    pixbuf.get_height() !== height) {
                    throw new Error(
                        `Unexpected frame size in ${file.get_path()}`);
                }

                const content = new St.ImageContent({
                    preferred_width: width,
                    preferred_height: height,
                });
                content.set_bytes(
                    coglContext,
                    pixbuf.read_pixel_bytes(),
                    Cogl.PixelFormat.RGBA_8888,
                    width,
                    height,
                    pixbuf.get_rowstride());

                frames.push(content);
            }

            digits[digit] = {
                frames,
                delays: info.delays,
            };
        }

        return {width, height, digits};
    }

    _buildWidget() {
        const root = new St.Widget({
            name: 'moeclock-root',
            layout_manager: new Clutter.FixedLayout(),
            reactive: false,
        });
        this._root = root;

        const panel = new St.Bin({
            name: 'moeclock-panel',
            x_expand: false,
            y_expand: false,
            reactive: true,
        });
        this._panel = panel;
        panel.connect('button-press-event', this._onDragBegin.bind(this));
        panel.connect('motion-event', this._onDragMotion.bind(this));
        panel.connect('button-release-event', this._onDragEnd.bind(this));
        root.add_child(panel);

        const content = new St.Widget({
            layout_manager: new Clutter.BoxLayout({
                orientation: Clutter.Orientation.VERTICAL,
            }),
        });
        content.x_align = Clutter.ActorAlign.CENTER;
        this._content = content;
        panel.set_child(content);

        const row = new St.Widget({
            layout_manager: new Clutter.BoxLayout({
                orientation: Clutter.Orientation.HORIZONTAL,
            }),
        });
        row.x_align = Clutter.ActorAlign.CENTER;
        this._row = row;
        content.add_child(row);

        // Actors that are currently not in the row live here, so they are
        // still owned (and destroyed) by the widget tree.
        const storage = new Clutter.Actor({
            name: 'moeclock-storage',
            visible: false,
            reactive: false,
            width: 0,
            height: 0,
        });
        this._storage = storage;
        root.add_child(storage);

        for (let i = 0; i < 6; i++)
            this._digits.push(new GifDigit(this._digitAssets));

        const colon1 = new Colon();
        const colon2 = new Colon();
        this._colons = [colon1, colon2];

        row.add_child(this._digits[0]);
        row.add_child(this._digits[1]);
        row.add_child(colon1);
        row.add_child(this._digits[2]);
        row.add_child(this._digits[3]);

        this._secondsActors = [colon2, this._digits[4], this._digits[5]];
        for (const actor of this._secondsActors)
            storage.add_child(actor);

        const dateLabel = new St.Label({
            name: 'moeclock-date',
            x_align: Clutter.ActorAlign.CENTER,
            reactive: false,
        });
        this._dateLabel = dateLabel;

        Main.layoutManager._backgroundGroup.add_child(root);
        this._applyLayout();
    }

    _onSettingChanged(key) {
        switch (key) {
        case 'scale':
            this._applyLayout();
            break;
        case 'x':
        case 'y':
            // While dragging the position is applied directly, and while
            // saving it both keys are written at once. Recalculating in
            // between would clamp the stored coordinates to the old ones.
            if (!this._drag && !this._savingPosition)
                this._placePanel();
            break;
        case 'show-seconds':
            this._setSecondsVisible(
                this._settings.get_boolean('show-seconds'));
            this._applyLayout();
            this._tick();
            break;
        case 'show-date':
            this._tick();
            break;
        case 'show-backdrop':
            this._applyPanelStyle();
            this._placePanel();
            break;
        case 'blink-colon':
            this._updateColonBlink(
                GLib.DateTime.new_now_local().get_second());
            break;
        case 'clock-format':
            this._tick();
            break;
        default:
            break;
        }
    }

    _applySettings() {
        this._setSecondsVisible(this._settings.get_boolean('show-seconds'));
        this._applyLayout();
    }

    _applyLayout() {
        const monitor = Main.layoutManager.primaryMonitor;
        if (!monitor || !this._root)
            return;

        this._root.set_position(monitor.x, monitor.y);
        this._root.set_size(monitor.width, monitor.height);

        const showSeconds = this._settings.get_boolean('show-seconds');
        const scale = this._settings.get_double('scale');
        const base = Math.min(230, Math.max(96, monitor.height * 0.16));
        const digitHeight = Math.max(60, Math.round(
            base * scale * (showSeconds ? 0.82 : 1.0)));
        const digitWidth = Math.round(
            digitHeight * this._assets.width / this._assets.height);
        const gap = Math.max(4, Math.round(digitHeight * 0.08));
        const colonWidth = Math.max(14, Math.round(digitHeight * 0.24));

        this._digitHeight = digitHeight;
        this._row.layout_manager.spacing = gap;
        this._content.layout_manager.spacing =
            Math.max(4, Math.round(digitHeight * 0.055));

        for (const digit of this._digits)
            digit.set_size(digitWidth, digitHeight);

        for (const colon of this._colons) {
            colon.set_size(colonWidth, digitHeight);
            colon.queue_repaint();
        }

        this._dateLabel.set_style(
            `font-size: ${Math.max(12, Math.round(digitHeight * 0.105))}px;` +
            'font-weight: 500;' +
            'color: rgba(255, 255, 255, 0.78);');

        this._applyPanelStyle();
        this._placePanel();
    }

    _applyPanelStyle() {
        if (!this._panel)
            return;

        const digitHeight = this._digitHeight;
        const paddingY = Math.round(digitHeight * 0.14);
        const paddingX = Math.round(digitHeight * 0.20);
        const radius = Math.round(Math.min(26, digitHeight * 0.16));
        const padding = `padding: ${paddingY}px ${paddingX}px;`;

        if (this._settings.get_boolean('show-backdrop')) {
            this._panel.set_style(
                'background-color: rgba(16, 14, 24, 0.72);' +
                'border: 1px solid rgba(255, 255, 255, 0.10);' +
                `border-radius: ${radius}px;` +
                padding);
        } else {
            this._panel.set_style(
                'background-color: transparent;' +
                'border-width: 0px;' +
                padding);
        }
    }

    _refreshPanelSize() {
        // Adding/removing children and changing styles does not always
        // invalidate the cached preferred size of the ancestors, so force a
        // relayout before measuring.
        this._row.queue_relayout();
        this._content.queue_relayout();
        this._panel.queue_relayout();

        const [, , naturalWidth, naturalHeight] =
            this._panel.get_preferred_size();
        this._panelWidth = naturalWidth || this._panel.width || 0;
        this._panelHeight = naturalHeight || this._panel.height || 0;
    }

    _placePanel() {
        if (!this._panel)
            return;

        const monitor = Main.layoutManager.primaryMonitor;
        if (!monitor)
            return;

        this._refreshPanelSize();
        const width = this._panelWidth;
        const height = this._panelHeight;
        let x = this._settings.get_int('x');
        let y = this._settings.get_int('y');

        if (x < 0)
            x = Math.round((monitor.width - width) / 2);
        if (y < 0)
            y = Math.round((monitor.height - height) / 2);

        this._setPanelPosition(x, y);
    }

    _setPanelPosition(x, y) {
        const monitor = Main.layoutManager.primaryMonitor;
        if (!monitor || !this._panel)
            return;

        const width = this._panelWidth || this._panel.width || 0;
        const height = this._panelHeight || this._panel.height || 0;
        const maxX = Math.max(0, monitor.width - width);
        const maxY = Math.max(0, monitor.height - height);

        this._panelX = Math.round(Math.min(Math.max(0, x), maxX));
        this._panelY = Math.round(Math.min(Math.max(0, y), maxY));

        this._panel.set_position(this._panelX, this._panelY);
    }

    _onDragBegin(actor, event) {
        if (event.get_button() !== 1)
            return Clutter.EVENT_PROPAGATE;

        const [x, y] = event.get_coords();
        this._drag = {
            pointerX: x,
            pointerY: y,
            panelX: this._panelX,
            panelY: this._panelY,
            moved: false,
        };
        return Clutter.EVENT_STOP;
    }

    _onDragMotion(actor, event) {
        if (!this._drag)
            return Clutter.EVENT_PROPAGATE;

        const [x, y] = event.get_coords();
        const dx = x - this._drag.pointerX;
        const dy = y - this._drag.pointerY;

        if (Math.abs(dx) + Math.abs(dy) > 2)
            this._drag.moved = true;

        this._setPanelPosition(this._drag.panelX + dx,
            this._drag.panelY + dy);
        return Clutter.EVENT_STOP;
    }

    _onDragEnd(actor, event) {
        if (!this._drag)
            return Clutter.EVENT_PROPAGATE;

        const moved = this._drag.moved;
        this._drag = null;

        if (moved) {
            // Grab both values before writing: each write emits 'changed'
            // synchronously, and a relayout in between would update the
            // cached panel position.
            const x = this._panelX;
            const y = this._panelY;

            this._savingPosition = true;
            try {
                this._settings.set_int('x', x);
                this._settings.set_int('y', y);
            } finally {
                this._savingPosition = false;
            }
        }
        return Clutter.EVENT_STOP;
    }

    _setSecondsVisible(visible) {
        if (this._secondsVisible === visible)
            return;

        this._secondsVisible = visible;
        if (!this._secondsActors)
            return;

        if (visible) {
            for (const actor of this._secondsActors) {
                if (actor.get_parent() === this._storage)
                    this._storage.remove_child(actor);
                if (actor.get_parent() !== this._row)
                    this._row.add_child(actor);
            }
            this._digits[4].setActive(true);
            this._digits[5].setActive(true);
        } else {
            for (const actor of this._secondsActors) {
                if (actor.get_parent() === this._row)
                    this._row.remove_child(actor);
                if (actor.get_parent() !== this._storage)
                    this._storage.add_child(actor);
            }
            this._digits[4].setActive(false);
            this._digits[5].setActive(false);
        }
    }

    _effectiveClockFormat() {
        const value = this._settings.get_string('clock-format');
        if (value !== 'system')
            return value;

        return this._interfaceSettings.get_string('clock-format') === '12h'
            ? '12h' : '24h';
    }

    _tick() {
        const now = GLib.DateTime.new_now_local();
        const hour = now.get_hour();
        const minute = now.get_minute();
        const second = now.get_second();
        const showSeconds = this._settings.get_boolean('show-seconds');
        const format = this._effectiveClockFormat();

        let displayHour = hour;
        let meridiem = '';
        if (format === '12h') {
            displayHour = hour % 12 || 12;
            meridiem = now.format('%p') || (hour < 12 ? 'AM' : 'PM');
        }

        const hours = String(displayHour).padStart(2, '0');
        const minutes = String(minute).padStart(2, '0');
        const seconds = String(second).padStart(2, '0');
        const blankHourTens = format === '12h' && displayHour < 10;

        this._digits[0].setDigit(hours[0]);
        this._digits[1].setDigit(hours[1]);
        this._digits[2].setDigit(minutes[0]);
        this._digits[3].setDigit(minutes[1]);

        this._setHourTensVisible(!blankHourTens);
        this._digits[0].setActive(!blankHourTens);
        this._digits[1].setActive(true);
        this._digits[2].setActive(true);
        this._digits[3].setActive(true);

        if (showSeconds) {
            this._digits[4].setDigit(seconds[0]);
            this._digits[5].setDigit(seconds[1]);
        }

        this._updateDate(now, meridiem);
        this._updateColonBlink(second);
    }

    _setHourTensVisible(visible) {
        if (this._hourTensVisible === visible)
            return;

        this._hourTensVisible = visible;
        const actor = this._digits[0];

        if (visible) {
            if (actor.get_parent() === this._storage)
                this._storage.remove_child(actor);
            if (actor.get_parent() !== this._row)
                this._row.insert_child_at_index(actor, 0);
        } else {
            if (actor.get_parent() === this._row)
                this._row.remove_child(actor);
            if (actor.get_parent() !== this._storage)
                this._storage.add_child(actor);
        }

        // The panel width changed, so keep the clock positioned correctly.
        this._placePanel();
    }

    _updateDate(now, meridiem) {
        const dayKey = now.format('%Y-%m-%d');
        if (dayKey !== this._dateKey) {
            this._dateKey = dayKey;
            this._dateText = this._capitalize(this._dateFormatter.format(
                new Date(now.get_year(), now.get_month() - 1,
                    now.get_day_of_month())));
        }

        let text = this._settings.get_boolean('show-date')
            ? this._dateText : '';
        if (meridiem)
            text = text ? `${text} · ${meridiem}` : meridiem;

        if (this._dateLabel.text !== text)
            this._dateLabel.set_text(text);

        const changed = this._setDateVisible(text.length > 0);
        if (changed)
            this._placePanel();
    }

    _setDateVisible(visible) {
        const parent = this._dateLabel.get_parent();
        if (visible) {
            if (parent === this._storage)
                this._storage.remove_child(this._dateLabel);
            if (this._dateLabel.get_parent() !== this._content) {
                this._content.add_child(this._dateLabel);
                this._dateLabel.show();
                return true;
            }
            this._dateLabel.show();
        } else {
            if (parent === this._content)
                this._content.remove_child(this._dateLabel);
            if (this._dateLabel.get_parent() !== this._storage) {
                this._storage.add_child(this._dateLabel);
                this._dateLabel.hide();
                return true;
            }
            this._dateLabel.hide();
        }
        return false;
    }

    _updateColonBlink(second) {
        if (!this._colons)
            return;

        if (!this._settings.get_boolean('blink-colon')) {
            for (const colon of this._colons) {
                colon.remove_transition('opacity');
                colon.opacity = 255;
            }
            return;
        }

        const target = second % 2 === 0 ? 255 : 90;
        for (const colon of this._colons) {
            if (Math.abs(colon.opacity - target) > 4) {
                colon.ease({
                    opacity: target,
                    duration: 220,
                    mode: Clutter.AnimationMode.EASE_IN_OUT_QUAD,
                });
            }
        }
    }

    _capitalize(text) {
        if (!text)
            return text;
        return text.charAt(0).toLocaleUpperCase() + text.slice(1);
    }
}
