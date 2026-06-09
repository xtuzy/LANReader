<script setup lang="ts">
import { ref, onMounted } from 'vue'

const serverip = ref("")

async function loadIP() {
    const ip = await fetch(`/api/server-ip`)

    const ipText = await ip.text()
    serverip.value = ipText
}

onMounted(async () => {
    await loadIP()
})

</script>

<template>
    <div>
        <h1>LAN Reader: 极简局域网内阅读器</h1>
        <h3>局域网访问地址: http://{{ serverip }}:5000</h3>

        <RouterLink to="/library">
            —— 点击进入书库 ——
        </RouterLink>
    </div>
</template>