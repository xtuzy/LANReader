<script setup lang="ts">
import { ref, computed, onMounted } from 'vue'
import { useRoute } from 'vue-router'

const route = useRoute()

const bookId = Number(route.params.id)

const scrollRef = ref<HTMLElement | null>(null)
// 当前页 / 总页数
const currentPage = ref(1)
const totalPages = ref(0) // 👉 你后端可以返回真实值

const ready = ref(false)

async function loadTotalPages() {
    const count = await fetch(`/api/book/${bookId}/count`)

    const countText = await count.text()
    totalPages.value = Number(countText) || 1

    const last = await fetch(`/api/book/${bookId}/last`)

    const lastText = await last.text()
    currentPage.value = Number(lastText) || 1
}

async function resetScroll() {
    if (scrollRef.value) {
        scrollRef.value.scrollTop = 0
    }
}

onMounted(async () => {
    await loadTotalPages()
    ready.value = true
})

// 图片 key（用于强制刷新）
const imgKey = ref(Date.now())

// 图片地址
const imgUrl = computed(() =>
    `/api/book/${bookId}/page/${currentPage.value}?t=${imgKey.value}`
)

// 上一页
async function prevPage() {
    if (currentPage.value > 1) {
        currentPage.value--
        await resetScroll()
    }
}

// 下一页
async function nextPage() {
    if (currentPage.value < totalPages.value) {
        currentPage.value++
        await resetScroll()
    }
}

// 输入跳转
function jumpPage() {
    if (currentPage.value < 1) currentPage.value = 1
    if (currentPage.value > totalPages.value)
        currentPage.value = totalPages.value
}

</script>

<template>
    <div class="page-container">
        <div class="scrollpage"  ref="scrollRef">
            <!-- 顶部工具栏 -->
            <div class="bar top-bar">
                <button @click="prevPage">← 上一页</button>

                <div class="center">
                    <input
                        v-model.number="currentPage"
                        class="page-input"
                    />
                    <span>/ {{ totalPages }}</span>

                    <button @click="jumpPage">⟳</button>
                </div>

                <button @click="nextPage">下一页 →</button>
            </div>

            <!-- 图片 -->
            <div class="viewer">
                <img v-if="ready" :src="imgUrl" />
            </div>

            <!-- 底部工具栏（同顶部） -->
            <div class="bar bottom-bar">
                <button @click="prevPage">← 上一页</button>

                <div class="center">
                    <input
                        v-model.number="currentPage"
                        class="page-input"
                    />
                    <span>/ {{ totalPages }}</span>

                    <button @click="jumpPage">⟳</button>
                </div>

                <button @click="nextPage">下一页 →</button>
            </div>
        </div>
    </div>
</template>

<style scoped>
.page-container {
    position: fixed;
    inset: 0;
    display: flex;
    flex-direction: column;

}

.scrollpage {
    width: 100%;
    display: flex;
    flex-direction: column;
    overflow: auto;        /* ⭐ 允许滚动 */
}

.bar {
    width: 100%;
    display: flex;
    align-items: center;
    justify-content: space-between;
    padding: 8px;
    background: #f5f5f5;
}

.center {
    display: flex;
    align-items: center;
    gap: 6px;
}

.page-input {
    width: 60px;
    text-align: center;
}

.viewer {
    display: flex;
    justify-content: center;
    padding: 10px;
    width: 100%; 
    height: auto;
}

.viewer img {
    width: 100%; /* ⭐ 关键：等于屏幕宽度 */
    height: auto;
    object-fit: contain;
}
</style>