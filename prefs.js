// MoeClock preferences
// SPDX-License-Identifier: GPL-2.0-or-later

import Adw from 'gi://Adw';
import Gtk from 'gi://Gtk';

import {ExtensionPreferences} from 'resource:///org/gnome/Shell/Extensions/js/extensions/prefs.js';

const FORMATS = ['system', '24h', '12h'];
const FORMAT_LABELS = ['Как в системе', '24 часа', '12 часов'];

export default class GifClockPreferences extends ExtensionPreferences {
    fillPreferencesWindow(window) {
        const settings = this.getSettings();

        const page = new Adw.PreferencesPage({
            title: 'Часы',
            icon_name: 'preferences-desktop-theme-symbolic',
        });

        const appearance = new Adw.PreferencesGroup({
            title: 'Внешний вид',
            description: 'Размер и оформление виджета на рабочем столе.',
        });
        page.add(appearance);

        const scaleAdjustment = new Gtk.Adjustment({
            lower: 0.5,
            upper: 2.5,
            step_increment: 0.1,
            page_increment: 0.5,
            value: settings.get_double('scale'),
        });
        const scaleRow = new Adw.SpinRow({
            title: 'Масштаб',
            subtitle: 'Размер цифр относительно автоматически выбранного',
            adjustment: scaleAdjustment,
            digits: 1,
        });
        scaleRow.connect('notify::value', () => {
            settings.set_double('scale', scaleRow.value);
        });
        appearance.add(scaleRow);

        const backdropRow = new Adw.SwitchRow({
            title: 'Фоновая подложка',
            subtitle: 'Полупрозрачная панель под часами',
            active: settings.get_boolean('show-backdrop'),
        });
        backdropRow.connect('notify::active', () => {
            settings.set_boolean('show-backdrop', backdropRow.active);
        });
        appearance.add(backdropRow);

        const positionGroup = new Adw.PreferencesGroup({
            title: 'Положение',
            description: 'Перетащите часы мышью прямо по рабочему столу.',
        });
        page.add(positionGroup);

        const resetRow = new Adw.ActionRow({
            title: 'Сбросить положение',
            subtitle: 'Вернуть часы в центр экрана',
        });
        const resetButton = new Gtk.Button({
            label: 'Сбросить',
            valign: Gtk.Align.CENTER,
        });
        resetButton.connect('clicked', () => {
            settings.set_int('x', -1);
            settings.set_int('y', -1);
        });
        resetRow.add_suffix(resetButton);
        resetRow.activatable_widget = resetButton;
        positionGroup.add(resetRow);

        const behaviour = new Adw.PreferencesGroup({
            title: 'Отображение',
        });
        page.add(behaviour);

        const secondsRow = new Adw.SwitchRow({
            title: 'Показывать секунды',
            active: settings.get_boolean('show-seconds'),
        });
        secondsRow.connect('notify::active', () => {
            settings.set_boolean('show-seconds', secondsRow.active);
        });
        behaviour.add(secondsRow);

        const dateRow = new Adw.SwitchRow({
            title: 'Показывать дату',
            active: settings.get_boolean('show-date'),
        });
        dateRow.connect('notify::active', () => {
            settings.set_boolean('show-date', dateRow.active);
        });
        behaviour.add(dateRow);

        const blinkRow = new Adw.SwitchRow({
            title: 'Мигать двоеточием',
            active: settings.get_boolean('blink-colon'),
        });
        blinkRow.connect('notify::active', () => {
            settings.set_boolean('blink-colon', blinkRow.active);
        });
        behaviour.add(blinkRow);

        const formatRow = new Adw.ComboRow({
            title: 'Формат времени',
            model: Gtk.StringList.new(FORMAT_LABELS),
        });
        formatRow.selected = Math.max(
            0, FORMATS.indexOf(settings.get_string('clock-format')));
        formatRow.connect('notify::selected', () => {
            settings.set_string('clock-format', FORMATS[formatRow.selected]);
        });
        behaviour.add(formatRow);

        window.add(page);
        window.set_default_size(520, 620);
    }
}
