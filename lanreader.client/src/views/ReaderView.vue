<script setup lang="ts">
import { ref, computed, onMounted } from 'vue'
import { useRoute } from 'vue-router'
// 目录面板显示控制
interface OutlineInfo {
    page: number
    title: string
}
const route = useRoute()

const bookId = Number(route.params.id)
// 页面评论
const comment = ref('')
const addCommentLoading = ref(false)
// 控制返回到顶部
const scrollRef = ref<HTMLElement | null>(null)
// 当前页 / 总页数
const currentPage = ref(1)
const totalPages = ref(0) // 👉 你后端可以返回真实值
// 控制图像加载时间
const ready = ref(false)

const showOutlineToc = ref(false);
const tocOutlineList = ref<OutlineInfo[]>([]);

const showCommentToc = ref(false);
const tocCommentList = ref<string[]>([]);
const enabledDarkMode = ref(false)

async function loadTotalPages() {
    const count = await fetch(`/api/book/${bookId}/count`)

    const countText = await count.text()
    totalPages.value = Number(countText) || 1

    const last = await fetch(`/api/book/${bookId}/last`)

    const lastText = await last.text()
    currentPage.value = Number(lastText) || 1
}

async function loadEnabledDarkMode(){
    const response = await fetch(`/api/book/${bookId}/page/${currentPage.value}/enabledDark`)
    enabledDarkMode.value = Number(await response.text()) == 1 ? true : false
}

async function resetScroll() {
    if (scrollRef.value) {
        scrollRef.value.scrollTop = 0
    }
}

onMounted(async () => {
    await loadTotalPages()
    await loadEnabledDarkMode()
    ready.value = true
    await loadComments()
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

// 添加书籍
async function addComment() {
    if (!comment.value.trim()) return

    addCommentLoading.value = true
    try {
        const response = await fetch(`/api/book/${bookId}/page/${currentPage.value}/addComment`, {
            method: 'POST',
            headers: {
                'Content-Type': 'application/json'
            },
            body: JSON.stringify({
                comment: comment.value
            })
        })

        if (!response.ok) {
            const msg = await response.text()
            alert('添加失败: ' + msg)
            return
        }

        comment.value = ''

    } finally {
        addCommentLoading.value = false
    }
}

async function toggleOutlineToc() {
    showOutlineToc.value = !showOutlineToc.value;
    if(showOutlineToc.value)
    {
        const response = await fetch(`/api/book/${bookId}/outlines`)
        tocOutlineList.value = await response.json()
    }
}

async function outlineGoToPage(page: number) {
    if (page <= totalPages.value)
    {
        currentPage.value = page;
        showOutlineToc.value = false;
        await resetScroll()
    }
}

async function toggleCommentToc() {
    showCommentToc.value = !showCommentToc.value;
    if(showCommentToc.value)
    {
        await loadComments()
    }
}

async function loadComments(){
    const response = await fetch(`/api/book/${bookId}/page/${currentPage.value}/comments`)
    tocCommentList.value = await response.json()
}

async function updateDarkMode() {

    try {
        const response = await fetch(`/api/book/${bookId}/page/${currentPage.value}/enabledDark`, {
            method: 'POST',
            headers: {
                'Content-Type': 'application/json'
            },
            body: JSON.stringify({
                enabledDark: enabledDarkMode.value
            })
        })

        if (!response.ok) {
            const msg = await response.text()
            alert('保存失败: ' + msg)
            return
        }
    } finally {
    }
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

            <!-- 底部评论行 -->
            <div style="display:flex; gap:10px; padding: 8px; margin-bottom:15px;">
                <input
                    v-model="comment"
                    placeholder="输入评论..."
                    style="flex:1; padding:6px;"
                />

                <button
                    @click="addComment"
                    :disabled="addCommentLoading"
                >
                    {{ addCommentLoading ? '添加中...' : '添加评论' }}
                </button>
            </div>
            <!-- 底部工具栏（同顶部） -->
            <div class="bar bottom-bar">
                <button @click="prevPage">← 上一页</button>
                <label>
                    Dark<input type="checkbox" v-model="enabledDarkMode" @change="updateDarkMode" />
                </label>
                <button @click="toggleCommentToc">
                    评论[{{tocCommentList.length}}]
                </button>
                <button @click="toggleOutlineToc">
                    目录
                </button>

                <button @click="nextPage">下一页 →</button>
            </div>

            <!-- 目录面板 -->
            <transition name="slide-up">
                <div v-if="showOutlineToc" class="toc-panel">
                    <div class="toc-item" 
                         v-for="(item, index) in tocOutlineList" 
                         :key="index"
                         @click="outlineGoToPage(item.page)">
                        <span class="toc-title">{{ item.title }}</span>

                        <span class="toc-page">
                            {{ item.page }}
                        </span>
                    </div>
                </div>
            </transition>

            <!-- Comment面板 -->
            <transition name="slide-up">
                <div v-if="showCommentToc" class="toc-panel">
                    <div class="toc-item" 
                         v-for="item in tocCommentList" 
                         :key="item">
                        {{ item }}
                    </div>
                </div>
            </transition>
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

/* 目录面板样式 */
.toc-panel {
    position: absolute;
    bottom: 60px; /* 高度留给底部工具栏 */
    left: 0;
    right: 0;
    max-height: 300px;
    background: #fff;
    border-top: 1px solid #ccc;
    overflow-y: auto;
    box-shadow: 0 -2px 8px rgba(0,0,0,0.15);
    z-index: 10;
}

.toc-item {
    display: flex;
    justify-content: space-between;
    align-items: center;

    padding: 10px;
    border-bottom: 1px solid #eee;
    cursor: pointer;
}

.toc-item:hover {
    background: #f0f0f0;
}

/* 弹出动画 */
.slide-up-enter-active, .slide-up-leave-active {
  transition: all 0.3s;
}
.slide-up-enter-from, .slide-up-leave-to {
  transform: translateY(100%);
  opacity: 0;
}

.toc-title {
    flex: 1;
    overflow: hidden;
    text-overflow: ellipsis;
    white-space: nowrap;
    color: #888;
}

.toc-page {
    flex-shrink: 0;
    margin-left: 12px;

    color: #888;
    font-size: 0.9em;
}
</style>