console.log('🚀 Mini App iniciada - Modo eventos SSE');
console.log('/////////////////////////////////////////////////////////////');

// Inicializar Telegram WebApp
const webApp = window.Telegram.WebApp;
webApp.ready();
webApp.expand();

// Elementos del DOM
const elements = {
    userAvatar: document.getElementById('userAvatar'),
    userName: document.getElementById('userName'),
    userStatus: document.getElementById('userStatus'),
    loading: document.getElementById('loading'),
    devicesContainer: document.getElementById('devicesContainer'),
    devicesGrid: document.getElementById('devicesGrid'),
    errorMessage: document.getElementById('errorMessage'),
    lastUpdate: document.getElementById('lastUpdate'),
    actionButtons: document.querySelector('.action-buttons'),
    connectionStatus: document.getElementById('connectionStatus')
};

// Estado de la aplicación
let appState = {
    user: null,
    devices: [],
    lastUpdate: null,
    isGuest: false,
    canControl: true,
    loading: false,
    eventSource: null
};

// Obtener datos de Telegram
const initData = webApp.initData;
const tgUser = webApp.initDataUnsafe?.user;
const baseUrl = 'https://fractural-uncriminally-ezra.ngrok-free.dev';

// Mostrar información básica inicial
if (tgUser) {
    const firstLetter = (tgUser.first_name?.[0] || '?').toUpperCase();
    elements.userAvatar.textContent = firstLetter;
    elements.userName.textContent = `${tgUser.first_name || ''} ${tgUser.last_name || ''}`.trim() || 'Usuario';
}

// ============================================
// FUNCIONES PRINCIPALES
// ============================================

function showError(message, isWarning = false) {
    if (!elements.errorMessage) return;
    
    elements.errorMessage.textContent = message;
    elements.errorMessage.style.backgroundColor = isWarning ? '#fff3cd' : '#ffebee';
    elements.errorMessage.style.color = isWarning ? '#856404' : '#c62828';
    elements.errorMessage.style.display = 'block';
    
    setTimeout(() => {
        elements.errorMessage.style.display = 'none';
    }, 3000);
}

function formatDate(date) {
    if (!date) return '';
    return new Date(date).toLocaleString('es-ES', {
        hour: '2-digit',
        minute: '2-digit',
        second: '2-digit'
    });
}

function updateUserUI(userData) {
    if (!userData) return;
    
    appState.user = userData;
    appState.isGuest = userData.esInvitado || false;
    appState.canControl = userData.puedeControlar !== false;
    
    elements.userName.textContent = userData.nombre || 'Usuario';
    
    if (userData.esInvitado) {
        elements.userStatus.innerHTML = '👤 <span style="color: #ff9800;">Invitado</span>';
        elements.userAvatar.style.backgroundColor = '#ff9800';
        
        if (!userData.puedeControlar) {
            elements.userStatus.innerHTML += ' <span style="color: #f44336;">(solo lectura)</span>';
        }
    } else {
        elements.userStatus.innerHTML = '✅ <span style="color: #4CAF50;">Usuario activo</span>';
        elements.userAvatar.style.backgroundColor = 'var(--tg-theme-accent-text-color, #0088cc)';
    }
}

function updateDeviceCounter() {
    const total = appState.devices.length;
    const active = appState.devices.filter(d => d.activo).length;
    
    let counterElement = document.querySelector('.device-counter');
    if (!counterElement) {
        counterElement = document.createElement('div');
        counterElement.className = 'device-counter';
        counterElement.style.cssText = `
            font-size: 14px;
            color: #999;
            margin-top: 8px;
            padding: 8px;
            background: var(--tg-theme-secondary-bg-color, #f5f5f5);
            border-radius: 8px;
            text-align: center;
        `;
        document.querySelector('.user-info')?.appendChild(counterElement);
    }
    
    counterElement.innerHTML = `
        📊 Total: ${total} | 
        <span style="color: #4CAF50;">🟢 ${active} activos</span> | 
        <span style="color: #f44336;">🔴 ${total - active} inactivos</span>
    `;
}

// ============================================
// CONEXIÓN SSE (Server-Sent Events)
// ============================================

function connectSSE() {
    if (appState.eventSource) {
        appState.eventSource.close();
    }

    console.log('🔌 Conectando a SSE...');
    
    const url = `${baseUrl}/api/miniapp/eventos?initData=${encodeURIComponent(initData)}`;
    appState.eventSource = new EventSource(url);

    appState.eventSource.onopen = () => {
        console.log('✅ Conexión SSE establecida');
        updateConnectionStatus(true);
        setTimeout(() => {
            loadDevices(false);
        }, 500);
    };


    appState.eventSource.onerror = (error) => {
        console.error('❌ Error en SSE:', error);
        updateConnectionStatus(false);
        
        setTimeout(() => {
            if (appState.eventSource) {
                appState.eventSource.close();
            }
            connectSSE();
        }, 5000);
    };

    // Escuchar eventos de cambio - VERSIÓN CORREGIDA
    appState.eventSource.addEventListener('cambio', (event) => {
        console.log('🔥 EVENTO CRUDO:', event);
        console.log('🔥 DATOS CRUDOS:', event.data);
        
        try {
            const data = JSON.parse(event.data);
            console.log('🔥 DATOS PARSEADOS:', data);
            
            // SOLO para CONTROL, lo ignoramos
            if (data.lugar === 'CONTROL') {
                console.log('ℹ Ignorando CONTROL');
                return;
            }
            
            // Buscar dispositivo por ID
            const device = appState.devices.find(d => d.id === data.deviceId);
            console.log('🎯 Dispositivo encontrado:', device);
            
            if (device) {
                console.log(`🔄 Actualizando dispositivo ${device.id} de ${device.activo} a ${data.activo}`);
                device.activo = data.activo;
                
                // Buscar tarjeta en el DOM
                const card = document.querySelector(`.device-card[data-device-id="${device.id}"]`);
                console.log('🎯 Tarjeta encontrada:', card);
                
                if (card) {
                    // Cambiar clase de la tarjeta
                    card.className = `device-card ${data.activo ? 'active' : 'inactive'}`;
                    
                    // Actualizar texto de estado
                    const statusText = card.querySelector('.status-text');
                    if (statusText) {
                        statusText.textContent = data.activo ? 'ACTIVO' : 'INACTIVO';
                    }
                    
                    // Actualizar indicador visual
                    const indicator = card.querySelector('.status-indicator');
                    if (indicator) {
                        indicator.className = `status-indicator ${data.activo ? 'active' : 'inactive'}`;
                    }
                    
                    // Actualizar botón - CON LA CORRECCIÓN DEL ONCLICK
                    const btn = card.querySelector('.device-btn');
                    if (btn && appState.canControl) {
                        // Calcular el nuevo estado para el onclick (el opuesto al actual)
                        const nuevoEstado = !data.activo;
                        // Escapar comillas simples en el lugar
                        const lugarSeguro = device.lugar.replace(/'/g, "\\'");
                        // Actualizar texto del botón
                        btn.innerHTML = data.activo ? '🔴 Desactivar' : '🟢 Activar';
                        // ACTUALIZAR EL ATRIBUTO ONCLICK - ¡ESTA ES LA LÍNEA CLAVE!
                        btn.setAttribute('onclick', `toggleDevice(${device.id}, ${nuevoEstado}, '${lugarSeguro}')`);           
                    }
                    
                    // Animación de pulso
                    card.style.animation = 'none';
                    card.offsetHeight;
                    card.style.animation = 'pulse 0.5s ease';
                    
                    console.log('✅ Vista actualizada');
                } else {
                    console.log('❌ No se encontró la tarjeta con data-device-id:', device.id);
                }
                
                // Actualizar contador
                updateDeviceCounter();
            } else {
                console.log('❌ No se encontró dispositivo para deviceId:', data.deviceId);
            }
            
        } catch (e) {
            console.error('❌ Error procesando evento:', e);
        }
    });
}

function updateConnectionStatus(connected) {
    let statusElement = document.getElementById('connectionStatus');
    
    if (!statusElement) {
        statusElement = document.createElement('div');
        statusElement.id = 'connectionStatus';
        statusElement.style.cssText = `
            display: flex;
            align-items: center;
            gap: 8px;
            margin-top: 8px;
            padding: 8px 12px;
            background: var(--tg-theme-secondary-bg-color, #f5f5f5);
            border-radius: 20px;
            font-size: 12px;
            justify-content: center;
        `;
        document.querySelector('.user-info')?.appendChild(statusElement);
    }
    
    statusElement.innerHTML = connected 
        ? '<span style="color:#4CAF50;">🟢 Conectado en tiempo real</span>'
        : '<span style="color:#f44336;">🔴 Reconectando...</span>';
}

// ============================================
// ACTUALIZACIÓN DE DISPOSITIVOS
// ============================================

function updateSingleDevice(deviceId, newState) {
    console.log(`🔄 Actualizando dispositivo ${deviceId} a: ${newState ? 'ACTIVO' : 'INACTIVO'}`);
    
    const deviceIndex = appState.devices.findIndex(d => d.id === deviceId);
    if (deviceIndex === -1) return;
    
    if (appState.devices[deviceIndex].activo === newState) {
        console.log('⚠️ Estado ya estaba actualizado');
        return;
    }
    
    appState.devices[deviceIndex].activo = newState;
    
    const card = document.querySelector(`.device-card[data-device-id="${deviceId}"]`);
    if (card) {
        card.className = `device-card ${newState ? 'active' : 'inactive'}`;
        
        const statusIndicator = card.querySelector('.status-indicator');
        const statusText = card.querySelector('.status-text');
        const deviceBtn = card.querySelector('.device-btn');
        
        if (statusIndicator) {
            statusIndicator.className = `status-indicator ${newState ? 'active' : 'inactive'}`;
        }
        
        if (statusText) {
            statusText.textContent = newState ? 'ACTIVO' : 'INACTIVO';
        }
        
        if (deviceBtn && appState.canControl) {
            deviceBtn.innerHTML = newState ? '🔴 Desactivar' : '🟢 Activar';
        }
        
        card.style.animation = 'none';
        card.offsetHeight;
        card.style.animation = 'pulse 0.5s ease';
        
        webApp.HapticFeedback.impactOccurred('soft');
    }
    
    updateDeviceCounter();
    elements.lastUpdate.textContent = `Evento: ${formatDate(new Date())}`;
}

// ============================================
// CARGAR DISPOSITIVOS INICIALES
// ============================================

async function loadDevices(showLoading = true) {
    console.log('📡 Cargando dispositivos iniciales...');
    
    try {
        if (showLoading) {
            elements.loading.style.display = 'block';
            elements.devicesContainer.style.display = 'none';
        }
        
        const response = await fetch(`${baseUrl}/api/miniapp/dispositivos?initData=${encodeURIComponent(initData)}`);
        const data = await response.json();
        
        console.log('📦 Datos iniciales:', data);
        
        if (!response.ok) {
            throw new Error(data.error || 'Error al cargar dispositivos');
        }

        appState.user = data.user;
        appState.devices = data.dispositivos || [];
        
        updateUserUI(data.user);
        renderDevices(appState.devices);
        
        elements.errorMessage.style.display = 'none';
        
        connectSSE();
        
    } catch (error) {
        console.error('❌ Error:', error);
        showError(error.message || 'Error de conexión');
    } finally {
        if (showLoading) {
            elements.loading.style.display = 'none';
            elements.devicesContainer.style.display = 'block';
        }
    }
}

// ============================================
// RENDERIZAR DISPOSITIVOS
// ============================================

function renderDevices(dispositivos) {
    if (!elements.devicesGrid) return;
    
    elements.devicesGrid.innerHTML = '';

    if (dispositivos.length === 0) {
        elements.devicesGrid.innerHTML = `
            <div class="empty-state">
                <div style="font-size: 48px; margin-bottom: 16px;">📭</div>
                <div style="font-size: 18px;">No tenés dispositivos asignados</div>
                <div style="font-size: 14px; color: #999; margin-top: 8px;">Contactá al administrador</div>
            </div>
        `;
        return;
    }

    const grouped = {};
    dispositivos.forEach(device => {
        const site = device.site || 'Sin sitio';
        if (!grouped[site]) grouped[site] = [];
        grouped[site].push(device);
    });

    for (const [siteName, devices] of Object.entries(grouped)) {
        const siteHeader = document.createElement('div');
        siteHeader.className = 'site-header';
        siteHeader.innerHTML = `<h3>🏢 ${siteName} (${devices.length})</h3>`;
        elements.devicesGrid.appendChild(siteHeader);

        const innerGrid = document.createElement('div');
        innerGrid.className = 'devices-grid';
        
        devices.forEach(device => {
            const card = document.createElement('div');
            card.className = `device-card ${device.activo ? 'active' : 'inactive'}`;
            card.setAttribute('data-device-id', device.id);
            
            const lugar = device.lugar || 'Sin lugar';
            const lugarSeguro = lugar.replace(/'/g, "\\'");
            
            card.innerHTML = `
                <div class="device-place">📍 ${lugar}</div>
                <div class="device-status">
                    <span class="status-indicator ${device.activo ? 'active' : 'inactive'}"></span>
                    <span class="status-text">${device.activo ? 'ACTIVO' : 'INACTIVO'}</span>
                </div>
                ${appState.canControl ? `
                    <button class="device-btn" onclick="toggleDevice(${device.id}, ${!device.activo}, '${lugarSeguro}')">
                        ${device.activo ? '🔴 Desactivar' : '🟢 Activar'}
                    </button>
                ` : `
                    <button class="device-btn" disabled style="opacity:0.5; cursor:not-allowed;">
                        ${device.activo ? '🔴 ACTIVO' : '⚪ INACTIVO'}
                    </button>
                `}
            `;
            innerGrid.appendChild(card);
        });

        elements.devicesGrid.appendChild(innerGrid);
    }

    updateDeviceCounter();
    elements.lastUpdate.textContent = `Cargado: ${formatDate(new Date())}`;
}

// ============================================
// CONTROL DE DISPOSITIVOS
// ============================================

async function controlAll(activar) {
    if (!appState.canControl) {
        showError('No tenés permisos para controlar dispositivos', true);
        return;
    }
    
    try {
        webApp.HapticFeedback.impactOccurred('medium');
        
        elements.actionButtons.style.opacity = '0.5';
        elements.actionButtons.style.pointerEvents = 'none';
        
        const response = await fetch(`${baseUrl}/api/miniapp/control/todos?initData=${encodeURIComponent(initData)}`, {
            method: 'POST',
            headers: { 'Content-Type': 'application/json' },
            body: JSON.stringify({ activar: activar })
        });

        if (!response.ok) {
            const error = await response.json();
            throw new Error(error.error || 'Error al ejecutar comando');
        }

        showError(`✅ Comando enviado: ${activar ? 'ACTIVAR' : 'DESACTIVAR'} todos`, true);
        webApp.HapticFeedback.notificationOccurred('success');

    } catch (error) {
        console.error('Error:', error);
        showError(error.message);
        webApp.HapticFeedback.notificationOccurred('error');
    } finally {
        elements.actionButtons.style.opacity = '1';
        elements.actionButtons.style.pointerEvents = 'auto';
    }
}

async function toggleDevice(deviceId, activar, lugar) {
    if (!appState.canControl) {
        showError('No tenés permisos para controlar dispositivos', true);
        return;
    }
    
    const button = event?.target;
    
    try {
        webApp.HapticFeedback.impactOccurred('light');
        
        if (button) {
            button.disabled = true;
            button.style.opacity = '0.5';
        }
        
        const response = await fetch(`${baseUrl}/api/miniapp/control/individual?initData=${encodeURIComponent(initData)}`, {
            method: 'POST',
            headers: { 'Content-Type': 'application/json' },
            body: JSON.stringify({ 
                deviceId: deviceId, 
                activar: activar 
            })
        });

        if (!response.ok) {
            const error = await response.text();
            throw new Error(error || 'Error al ejecutar comando');
        }

        showError(`✅ Comando enviado a ${lugar}`, true);
        webApp.HapticFeedback.notificationOccurred('success');

    } catch (error) {
        console.error('Error:', error);
        showError(error.message);
        webApp.HapticFeedback.notificationOccurred('error');
    } finally {
        if (button) {
            button.disabled = false;
            button.style.opacity = '1';
        }
    }
}

// ============================================
// ESTILOS
// ============================================

function addStyles() {
    if (document.getElementById('app-styles')) return;
    
    const style = document.createElement('style');
    style.id = 'app-styles';
    style.textContent = `
        @keyframes pulse {
            0% { transform: scale(1); }
            50% { transform: scale(1.02); background-color: rgba(76, 175, 80, 0.1); }
            100% { transform: scale(1); }
        }
        
        .device-card {
            transition: all 0.3s ease;
        }
        
        .empty-state {
            grid-column: 1/-1;
            text-align: center;
            padding: 40px 20px;
            background: var(--tg-theme-secondary-bg-color, #f9f9f9);
            border-radius: 16px;
            border: 2px dashed var(--tg-theme-hint-color, #ccc);
        }
        
        .device-counter {
            animation: slideDown 0.3s ease;
        }
        
        @keyframes slideDown {
            from {
                opacity: 0;
                transform: translateY(-10px);
            }
            to {
                opacity: 1;
                transform: translateY(0);
            }
        }
    `;
    document.head.appendChild(style);
}

// ============================================
// INICIALIZACIÓN
// ============================================

addStyles();

window.controlAll = controlAll;
window.toggleDevice = toggleDevice;

document.addEventListener('DOMContentLoaded', () => {
    console.log('📱 Iniciando app...');
    
    if (tgUser) {
        const firstLetter = (tgUser.first_name?.[0] || '?').toUpperCase();
        elements.userAvatar.textContent = firstLetter;
    }
    
    loadDevices(true);
});



// ============================================
// 🚀 SOLUCIÓN: MANEJAR VISIBILIDAD DE LA APP
// ============================================


// Detectar cuando el usuario vuelve a la app - VERSIÓN OPTIMIZADA
// ============================================
// 🚀 SOLUCIÓN: MANEJAR VISIBILIDAD DE LA APP
// ============================================

// Detectar cuando el usuario vuelve a la app - VERSIÓN ÚNICA Y OPTIMIZADA
document.addEventListener('visibilitychange', () => {
    if (!document.hidden) {
        console.log('👋 Usuario volvió a la app - Refrescando datos...');
        
        // Verificar si SSE está realmente caído
        if (!appState.eventSource || appState.eventSource.readyState === EventSource.CLOSED) {
            console.log('🔄 Conexión SSE caída, reconectando...');
            connectSSE();
        } else {
            console.log('✅ Conexión SSE activa, solo refrescando datos...');
        }
        
        // Pequeña pausa para estabilizar
        setTimeout(() => {
            loadDevices(false);
        }, 300);
    }
});

// Detectar cuando la app entra en background (solo log, no acción)
window.addEventListener('blur', () => {
    console.log('😴 App en background');
});

// Heartbeat cada 60 segundos (menos ruido)
let heartbeatInterval = setInterval(() => {
    if (!document.hidden && appState.eventSource?.readyState === EventSource.OPEN) {
        console.log('💚 Conectado');
    }
}, 60000);

// ============================================
// 🛡️ MANEJO DE ERRORES DE RED
// ============================================

window.addEventListener('online', () => {
    console.log('🌐 Internet recuperado');
    setTimeout(() => {
        loadDevices(false);
        if (!appState.eventSource || appState.eventSource.readyState === EventSource.CLOSED) {
            connectSSE();
        }
    }, 1000);
});

window.addEventListener('offline', () => {
    console.log('⚠️ Sin internet');
    updateConnectionStatus(false);
});

// Limpiar todo al cerrar
window.addEventListener('beforeunload', () => {
    clearInterval(heartbeatInterval);
    if (appState.eventSource) {
        appState.eventSource.close();
    }
});