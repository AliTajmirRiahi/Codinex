import { ComposerController } from '../../js/controllers/composerController.js';
import { ComposerView } from '../../js/views/composerView.js';
import { getState } from '../../js/state/appState.js';
import { EVENTS } from '../../js/constants/events.js';
import { createMessageDispatcher } from '../../../Shared/bridge/messageDispatcher.js';

test('recognizes the Windows event trigger and leaves punctuation and existing triggers intact', () => {
    const detect = (text) => ComposerView.prototype.detectTrigger(text, text.length);

    expect(detect('Crash !1026')).toMatchObject({ symbol: '!', type: 'references', filter: '1026' });
    expect(detect('Crash!')).toBeNull();
    expect(detect('#file:Report')).toMatchObject({ type: 'references', typeFilter: 'file', filter: 'Report' });
    expect(detect('@review')).toMatchObject({ type: 'agents', filter: 'review' });
    expect(detect('/document')).toMatchObject({ type: 'commands', filter: 'document' });
});

test('loads event references on demand, filters the picker, and attaches and removes the selected event', () => {
    document.body.innerHTML = `
        <div id="input-container">
            <div class="input-context-row"><div id="contextInput"></div></div>
            <div id="userInput" contenteditable="true"></div>
            <button id="contextBtn"></button>
            <button id="send-btn"></button>
            <div id="composer-menu" class="composer-menu hidden"></div>
        </div>`;

    global.CSS = { escape: (value) => value.replace(/:/g, '\\:') };
    const view = new ComposerView({ onSend: jest.fn() });
    const transport = { send: jest.fn() };
    const controller = new ComposerController(view, transport);
    view.setOnChange((context) => controller.handleInput(context));
    view.setOnContextClicked((context) => controller.handleContextClick(context));
    Object.defineProperty(view.input, 'innerText', { get: () => view.input.textContent });

    const type = (text) => {
        view.input.textContent = text;
        view.input.focus();
        const range = document.createRange();
        range.setStart(view.input.firstChild, text.length);
        range.collapse(true);
        window.getSelection().removeAllRanges();
        window.getSelection().addRange(range);
        view.input.dispatchEvent(new Event('input'));
    };

    expect(transport.send).not.toHaveBeenCalled();
    type('Explain !');
    expect(view.menu.textContent).toContain('Reading Windows events');
    type('Explain !1026');
    expect(transport.send).toHaveBeenCalledTimes(1);
    expect(transport.send).toHaveBeenCalledWith(EVENTS.GET_WINDOWS_EVENTS, {});

    const first = { id: 'windows-event:Application:1', type: 'Log', name: '#1026 Runtime <tag>', description: 'Application <img src=x>' };
    const second = { id: 'windows-event:System:2', type: 'Log', name: '#7031 Service Control Manager', description: 'System Error' };
    const dispatch = createMessageDispatcher({ onWindowsEventsLoaded: (payload) => controller.handleWindowsEventsLoaded(payload) });
    dispatch({ type: EVENTS.WINDOWS_EVENTS_LOADED, payload: { events: [first, second], limit: 4 } });

    expect(view.menu.querySelectorAll('button')).toHaveLength(1);
    expect(view.menu.querySelector('.item-name').textContent).toBe(first.name);
    expect(view.menu.querySelector('img')).toBeNull();
    view.input.dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter', cancelable: true }));
    expect(getState().composer.selectedReferences).toEqual([first]);
    expect(getState().composer.draftText).toBe('Explain #1026 Runtime <tag>');
    expect(document.querySelector('.context-chip-text').textContent).toBe(first.name);

    document.querySelector('.context-chip-remove').click();
    expect(getState().composer.selectedReferences).toEqual([]);

    document.querySelector('#contextBtn').click();
    const windowsLog = Array.from(view.menu.querySelectorAll('button')).find((button) => button.textContent.includes('Windows Log'));
    windowsLog.click();
    expect(view.menu.textContent).toContain(second.name);
    view.menu.querySelectorAll('button')[1].click();
    expect(getState().composer.selectedReferences).toEqual([second]);

    type('Explain !');
    view.input.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', cancelable: true }));
    dispatch({ type: EVENTS.WINDOWS_EVENTS_LOADED, payload: { events: [first, second], limit: 4 } });
    expect(view.menu.classList.contains('hidden')).toBe(true);
    document.querySelector('#contextBtn').click();
    expect(view.menu.textContent).toContain('Windows Log');
});
