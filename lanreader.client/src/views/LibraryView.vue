<script setup lang="ts">
import { ref, onMounted } from 'vue'

interface BookInfo {
    id: number
    name: string
    description: string
    lastReadTime: string
}

const books = ref<BookInfo[]>([])
const filePathInput = ref('')
const loading = ref(false)

async function loadBooks() {
    const response = await fetch('/api/books')
    books.value = await response.json()
}

onMounted(loadBooks)

// 添加书籍
async function addBook() {
    if (!filePathInput.value.trim()) return

    loading.value = true
    try {
        const response = await fetch('/api/books/add', {
            method: 'POST',
            headers: {
                'Content-Type': 'application/json'
            },
            body: JSON.stringify({
                filePath: filePathInput.value
            })
        })

        if (!response.ok) {
            const msg = await response.text()
            alert('添加失败: ' + msg)
            return
        }

        filePathInput.value = ''

        // 重新刷新列表
        await loadBooks()

    } finally {
        loading.value = false
    }
}
</script>

<template>

    <div class="list">
        <!-- 顶部工具栏 -->
        <div style="display:flex; gap:10px; margin-bottom:15px;">
            <input
                v-model="filePathInput"
                placeholder="输入文件路径..."
                style="flex:1; padding:6px;"
            />

            <button
                @click="addBook"
                :disabled="loading"
            >
                {{ loading ? '添加中...' : '添加书籍' }}
            </button>
        </div>

        <!-- 书籍列表 -->
        <div v-for="book in books" :key="book.id"
            class="book-item">

            <RouterLink :to="`/reader/${book.id}`">
                <div style="font-weight:bold;">
                    {{ book.name }}
                </div>
                <div v-if="book.description" style="font-size:12px; color:#888;">
                    注：{{ book.description }}
                </div>
                <div style="font-size:12px; color:#888;">
                    最后阅读：{{ book.lastReadTime }}
                </div>
            </RouterLink>

        </div>
    </div>
</template>

<style scoped>
.list {
    display: flex;
    flex-direction: column;
    gap: 10px;
}

.book-item {
    padding: 10px;
    border-bottom: 1px solid #ddd;
}
</style>